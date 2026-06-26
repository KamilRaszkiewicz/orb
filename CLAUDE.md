# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

A personal **Opening Range Breakout (ORB)** trading dashboard. The backend
subscribes to the **non-premium** Finnhub trade WebSocket, persists **raw trades**
to a **PostgreSQL + TimescaleDB hypertable**, derives candles as a Timescale
**continuous aggregate**, and streams realtime updates to a React charting
frontend. See [README.md](README.md) for setup and Finnhub free-tier caveats.

## Commands

Three pieces: the database, the backend, the frontend.

**Database** (TimescaleDB via Docker; schema auto-applied on first start):
```powershell
docker compose up -d                                  # from repo root
# Existing DB instead? apply the schema manually:
#   psql "<conn>" -f schema/schema.sql
```

**Backend** (run from `server/server/`, ASP.NET Core / .NET 10, listens on
`http://localhost:5119`; the solution `Orb.slnx` is one level up in `server/`):
```powershell
dotnet build
dotnet run                                            # serves REST + SignalR hub
dotnet user-secrets set "Finnhub:ApiKey" "KEY"        # required before live data flows
# Override the DB if needed:
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=...;Database=orb;Username=...;Password=..."
```

**Frontend** (`web/`, Vite + React + TS, dev server on `http://localhost:5173`):
```powershell
npm install
npm run dev            # dev server (no typecheck)
npm run build          # tsc typecheck + vite production build
```

There is **no test project** in this repo yet. The backend boots even when the DB
or Finnhub key is unavailable — it logs and degrades (the feed retries 401s with
backoff; DB-init failure in the hosted service is caught so the host stays up),
but DB-backed endpoints will error until PostgreSQL is reachable and the schema
applied.

## Architecture

The central design constraint is a **hard separation between data ingestion and
presentation** so historical data can be stored/analysed independently of the UI.
Understanding the pipeline requires reading across these layers:

```
Finnhub WS/REST → FinnhubFeed → CandleAggregator → MarketDataService → SignalR → React
                  (ingestion boundary)  (in-memory)  │   │  (push, forming candles + signals)
                          │                           │   └→ StrategyEngine → signals (live, table)
                          │ raw trades (batched COPY) │
                          ▼                           ▼
                Timescale hypertable `trades` ──► continuous aggregate `candles_1m`
                  (the only stored market data)        ▲
                                                        │ GET /candles, BacktestRunner read here
```

### Backend (`server/`)

- **`Finnhub/FinnhubFeed.cs`** is the *only* thing that talks to the Finnhub
  trade socket. It owns the single `ClientWebSocket`, handles reconnect with
  exponential backoff, and re-subscribes the full desired symbol set on every
  (re)connect. It emits normalised `Trade` ticks via a `TradesReceived` event and
  knows nothing about candles, storage, or transport.
- **`Ingestion/CandleAggregator.cs`** is pure trades→candles logic, kept
  **in-memory only** (it is *not* the persistence path — candles are derived in
  Timescale). It exists to drive low-latency realtime updates (forming candles)
  and live strategy signals. Trades arrive serially from the feed's receive loop,
  so per-symbol state needs no locking.
- **`Ingestion/MarketDataService.cs`** (a `BackgroundService`) is the **only**
  bridge from ingestion to presentation. The feed's synchronous callback enqueues
  onto two channels so the receive loop never blocks: (1) raw `Trade`s → a batched
  consumer bulk-`COPY`s them into the `trades` hypertable; (2) `CandleUpdate`s from
  the aggregator → broadcast to the per-symbol SignalR group, and on a **closed**
  candle, run through the `StrategyEngine` (signals persisted + pushed). Startup DB
  init is wrapped in try/catch so a DB outage can't stop the host.
- **`Analysis/`** — strategy engine + backtester. The key principle: a strategy
  (`IStrategy.OnClosedCandle`) is a **deterministic, stateful function over closed
  candles**, written once and run in two modes — live (fed by
  `MarketDataService`) and backtest (`BacktestRunner` replays stored candles
  through the *same* class), so results match. `OrbStrategy` is session-aware
  (09:30 ET via `EtClock`, DST-safe) with an optional EMA trend filter;
  `EmaCrossStrategy` is fast/slow EMA. `StrategyFactory` maps `(type, paramsJson)`
  → instance; `StrategyEngine` holds reloadable per-symbol instances and dispatches
  closed candles. Indicators (`Ema`) are incremental (O(1)/candle). **Backend is
  the source of truth for signals**; the frontend EMA lines are display-only.
- **`Storage/`** — **Dapper + PostgreSQL/TimescaleDB** (raw SQL, no ORM).
  `NpgsqlConnectionFactory` opens a connection per call (`Create`/`CreateAsync`);
  Dapper maps snake_case columns to PascalCase via
  `DefaultTypeMap.MatchNamesWithUnderscores` (set in `Program.cs`). The schema is
  **not** created from code — it lives in `schema/schema.sql` (Timescale
  hypertables / continuous aggregates can't be created in a transaction);
  `DatabaseInitializer.VerifyAsync` only checks connectivity + that the schema is
  applied. Repositories are **stateless singletons**:
  - `ITradeRepository` bulk-inserts raw trades via Npgsql **binary `COPY`** (the
    only thing written for market data).
  - `ICandleRepository` **reads** canonical 1-minute candles from the
    `candles_1m` continuous aggregate (no writes — candles are derived).
  - `ITickerRepository`, `IStrategyConfigRepository` (params stored as **JSON** so
    new strategy types need no schema change), `ISignalRepository` (the trade log)
    hit normal tables.
- **`Realtime/MarketHub.cs`** — SignalR hub. Clients join a **group per symbol**
  and receive both `Candle` and `Signal` pushes for it.
- **`Api/`** — REST controllers: `Tickers` (watchlist; add resolves Finnhub
  `profile2`→`search`, subscribes the feed; remove reverses it + clears the
  engine), `Candles` (history), `Strategies` (per-ticker config; PUT triggers a
  live `StrategyEngine.ReloadAsync`), `Backtest` (replay → P&L report), `Signals`
  (persisted trade log).

### Frontend (`web/`)

- Talks **only** to the backend, never to Finnhub. `src/api.ts` (REST) and
  `src/signalr.ts` (hub client) are the transport boundary.
- `src/ChartView.tsx` loads candle history once, then keeps a local 1-minute
  `Map` in sync via SignalR. Each live candle is merged into the current display
  bucket and pushed to the chart with `series.update`.
- `src/candles.ts` holds presentation-side analysis: **display-interval resampling**
  (1/2/5/15m computed client-side from canonical 1-min candles), an EMA overlay
  helper, and **ORB box** computation (opening range from 09:30 ET, DST via `Intl`
  `America/New_York`). This ORB box is a *visual guide*; the backend `OrbStrategy`
  is what actually fires signals.
- Strategy UI lives in the right pane (`src/App.tsx` tabs): `StrategyPanel`
  (per-ticker config, Save → PUT), `BacktestPanel` (run + P&L report table),
  `SignalsLog` (history + live). `ChartView` overlays signal **markers** (history
  via `getSignals` + live via `hub.onSignal`) and EMA lines whose periods are
  derived from the symbol's strategy config (`src/strategies.ts`).

## Conventions & gotchas

- **Ports are hardcoded in two places that must stay in sync:** the CORS origins
  in `server/Program.cs` (`5173`) and the backend base URL in `web/src/api.ts`
  (`5119`, overridable via `VITE_API_BASE`). SignalR requires
  `AllowCredentials()`, so CORS uses explicit origins, not `AllowAnyOrigin`.
- **The Finnhub key never reaches the browser** — it's attached server-side in
  `FinnhubRestClient` / `FinnhubFeed`. Supply it via user-secrets or the
  `FINNHUB_API_KEY` env var (a `PostConfigure` maps the bare env var onto
  `FinnhubOptions.ApiKey`).
- **Time unit boundaries:** the C# domain works in **unix milliseconds**; the
  `trades` hypertable stores **`timestamptz`** (converted on COPY); the
  `candles_1m` query converts `bucket` back to **unix ms**; the API/SignalR edge
  emits **unix seconds** (what lightweight-charts expects). Watch which layer
  you're in.
- **Schema is external.** It is not generated from code — edit
  `schema/schema.sql`. Hypertables (`create_hypertable`) and continuous aggregates
  (`CREATE MATERIALIZED VIEW ... WITH (timescaledb.continuous)`) can't run inside a
  transaction, so don't try to batch-execute the whole file from C#; apply it via
  `psql` or the docker-compose initdb mount.
- **Candles are derived, never written.** Persisting market data = inserting raw
  trades. `candles_1m` uses Timescale **real-time aggregation** (on by default),
  so reads include the most recent trades even before the refresh policy
  materializes them. Coarser candles (5m/15m) are produced by **client-side
  resampling** of 1-min; a hierarchical CAGG is sketched (commented) in the schema.
