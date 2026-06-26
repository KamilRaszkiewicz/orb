# ORB Trading Dashboard

A personal web app for **Opening Range Breakout (ORB)** trading. You build a
watchlist of tickers; the backend pulls their metadata from the Finnhub REST API,
subscribes to the **non-premium** Finnhub trade WebSocket, stores the **raw
trades** in a **PostgreSQL + TimescaleDB** hypertable, derives OHLCV candles as a
Timescale **continuous aggregate**, and streams realtime updates to a React
charting UI.

## Architecture

The whole point of the design is a hard separation between **data ingestion** and
**presentation**, so historical data can be stored and analysed independently of
the UI. The storage rule: **persist raw trades; derive candles in the database.**

```
Finnhub REST/WS ─► [ INGESTION (backend) ]
  (trades)          FinnhubFeed
                        │
            ┌───────────┴───────────────┐
            │ raw trades (batched COPY)  │ in-memory CandleAggregator
            ▼                            ▼
   TimescaleDB hypertable        MarketDataService ─► SignalR ─► [ PRESENTATION (React) ]
   `trades`  ──(continuous        (orchestration)      push        lightweight-charts
   aggregate)──►  `candles_1m` ◄──────── read (history + backtest)  + ORB / EMA / signals
```

- **`server/`** — ASP.NET Core (.NET 10).
  - `Finnhub/` — REST client (symbol search + profile) and the WebSocket feed
    (`FinnhubFeed`): the only thing that talks to Finnhub. Handles reconnect and
    re-subscription. Knows nothing about candles or the UI.
  - `Ingestion/` — `CandleAggregator` (in-memory trades→candles, drives realtime
    + strategies only) and `MarketDataService` (hosted service: raw trades →
    batched COPY into the hypertable; candle updates → SignalR + strategies; via
    channels, so the receive loop never blocks).
  - `Analysis/` — strategy engine + backtester (see below).
  - `Storage/` — Dapper + PostgreSQL/TimescaleDB (raw SQL). Repositories behind
    interfaces; raw trades go to the `trades` hypertable, candles are **read** from
    the `candles_1m` continuous aggregate. Schema lives in `schema/schema.sql`.
  - `Realtime/` — SignalR `MarketHub`; clients join a group per symbol.
  - `Api/` — REST controllers: watchlist, candle history, strategy config,
    backtest, and the signal log.
- **`web/`** — React + Vite + TypeScript + `lightweight-charts`.
  - Talks only to the backend (never to Finnhub). Loads candle history, then
    keeps in sync over SignalR.
  - Display interval (1/2/5/15m) is **resampled on the client** from the canonical
    1-minute candles, and the **ORB window** (opening range from 09:30 ET) is a
    pure analysis overlay — keeping the ingestion layer simple.
  - Right pane: per-ticker strategy config, backtest runner, and live signal log.

The Finnhub API key stays server-side and never reaches the browser.

## Strategies, signals & backtesting

Core idea: a strategy is a **deterministic function over closed candles**, written
once and run two ways — **live** (fed by the realtime aggregator) and **backtest**
(the same class replayed over stored candles) — so the two agree.

- **Strategies** (`server/Analysis/`): `OrbStrategy` (opening-range breakout,
  09:30 ET session-aware with an optional EMA trend filter) and `EmaCrossStrategy`
  (fast/slow EMA cross). Each is configured **per ticker** (stored as JSON) in the
  *Strategies* tab; saving reloads the live engine immediately.
- **Signals** are persisted as the trade log and pushed live over SignalR — shown
  as ▲/▼ markers on the chart and in the *Signals* tab.
- **Backtest** (*Backtest* tab): runs a configured strategy over your stored
  history and returns a P&L report (trades, win rate, total return). Because
  candles are aggregated locally, a symbol only has history from when you added it.
- The backend is the **source of truth for signals**; EMA lines drawn on the chart
  are a display aid only.

## Prerequisites

- **.NET 10 SDK** (already installed)
- **Node.js 20+** (for the frontend)
- **PostgreSQL 15+ with the TimescaleDB extension** — easiest via the provided
  `docker-compose.yml` (Docker required)
- A free **Finnhub API key** — https://finnhub.io/register

## Setup

### 1. Database — start TimescaleDB

```powershell
docker compose up -d        # from the repo root
```

This starts TimescaleDB on `localhost:5432` (db/user/password all `orb`) and
**applies `schema/schema.sql` automatically** on first start (it's mounted into
the image's init directory). To use an existing PostgreSQL+TimescaleDB instead,
apply the schema yourself and point the backend at it:

```powershell
psql "host=... dbname=orb user=... password=..." -f schema/schema.sql
cd server/server
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=...;Port=5432;Database=orb;Username=...;Password=..."
```

### 2. Backend — provide the Finnhub key

Use user-secrets (recommended, keeps it out of source control):

```powershell
cd server/server
dotnet user-secrets set "Finnhub:ApiKey" "YOUR_FINNHUB_KEY"
```

Or set the `FINNHUB_API_KEY` environment variable.

### 3. Frontend — install dependencies

```powershell
cd web
npm install
```

## Running (two terminals + the DB)

```powershell
# DB (once): docker compose up -d

# Terminal 1 — backend (http://localhost:5119)
cd server/server
dotnet run
```

```powershell
# Terminal 2 — frontend (http://localhost:5173)
cd web
npm run dev
```

Open http://localhost:5173, search for a symbol (e.g. `AAPL`), add it to the
watchlist, and the chart starts building candles live.

## Run the whole stack with Docker

Builds and runs DB + backend + frontend together:

```powershell
echo "FINNHUB_API_KEY=your_key" > .env   # see .env.example
docker compose up -d --build
```

Then open http://localhost:5173. The browser calls the backend on
`http://localhost:5119` (baked into the frontend build as `VITE_API_BASE`) and the
backend reaches Postgres over the compose network as `timescaledb`. Ports:
frontend `5173`, backend `5119`, postgres `5432`.

> Note: `VITE_API_BASE` is baked at build time, so if you change the backend's
> host port, rebuild the frontend image (`docker compose build frontend`). The
> backend CORS allowlist must include the frontend origin (`http://localhost:5173`).

## Notes & limitations

- **Free Finnhub tier:** the non-premium WebSocket covers US stocks, forex and
  crypto, but realtime US-stock trades can be delayed/limited and only flow
  during market hours. Crypto symbols (e.g. `BINANCE:BTCUSDT`) trade 24/7 and are
  the easiest way to see live candles immediately.
- **Candles are derived from locally-captured trades**, so a symbol only gets
  history from the moment you add it (the backend keeps ingesting as long as it
  runs). `candles_1m` uses Timescale real-time aggregation, so the latest minute
  shows up immediately.
- The **raw `trades` hypertable** is your source of truth — keep it and you can
  recompute any aggregation/analysis later. TimescaleDB compression/retention
  policies are sketched (commented) in `schema/schema.sql`.
- The backend tolerates a missing DB at startup (logs and degrades); DB-backed
  endpoints just error until PostgreSQL is reachable and the schema applied.

## Configuration (`server/server/appsettings.json`)

| Setting | Default | Meaning |
| --- | --- | --- |
| `ConnectionStrings:Postgres` | `Host=localhost;…;Database=orb;Username=orb;Password=orb` | TimescaleDB connection |
| `Finnhub:ApiKey` | _(empty)_ | API token (prefer user-secrets / env var) |
| `MarketData:CandleIntervalSeconds` | `60` | In-memory base candle length (realtime) |
