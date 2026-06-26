import type {
  BacktestReport,
  BacktestRequest,
  Candle,
  SearchResult,
  Signal,
  StrategyConfig,
  Ticker,
} from "./types";

// Backend base URL. Override with VITE_API_BASE if you change the server port.
export const API_BASE =
  (import.meta.env.VITE_API_BASE as string | undefined) ?? "http://localhost:5119";

async function json<T>(res: Response): Promise<T> {
  if (!res.ok) {
    const text = await res.text().catch(() => "");
    throw new Error(text || `${res.status} ${res.statusText}`);
  }
  return res.json() as Promise<T>;
}

export const api = {
  getTickers: () => fetch(`${API_BASE}/api/tickers`).then(json<Ticker[]>),

  searchSymbols: (q: string) =>
    fetch(`${API_BASE}/api/tickers/search?q=${encodeURIComponent(q)}`).then(json<SearchResult[]>),

  addTicker: (symbol: string) =>
    fetch(`${API_BASE}/api/tickers`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ symbol }),
    }).then(json<Ticker>),

  removeTicker: async (symbol: string) => {
    const res = await fetch(`${API_BASE}/api/tickers/${encodeURIComponent(symbol)}`, {
      method: "DELETE",
    });
    if (!res.ok && res.status !== 404) throw new Error(`Failed to remove ${symbol}`);
  },

  getCandles: (symbol: string, fromSec?: number) => {
    const qs = fromSec ? `?fromSec=${fromSec}` : "";
    return fetch(`${API_BASE}/api/candles/${encodeURIComponent(symbol)}${qs}`).then(json<Candle[]>);
  },

  // --- Strategies ---
  getStrategyTypes: () =>
    fetch(`${API_BASE}/api/strategies/types`).then(json<StrategyConfig[]>),

  getStrategies: (symbol: string) =>
    fetch(`${API_BASE}/api/strategies/${encodeURIComponent(symbol)}`).then(json<StrategyConfig[]>),

  saveStrategies: async (symbol: string, configs: StrategyConfig[]) => {
    const res = await fetch(`${API_BASE}/api/strategies/${encodeURIComponent(symbol)}`, {
      method: "PUT",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(configs),
    });
    if (!res.ok) throw new Error((await res.text()) || "Failed to save strategies");
  },

  // --- Backtest + signals ---
  runBacktest: (req: BacktestRequest) =>
    fetch(`${API_BASE}/api/backtest`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(req),
    }).then(json<BacktestReport>),

  getSignals: (symbol: string, fromSec?: number) => {
    const qs = fromSec ? `?fromSec=${fromSec}` : "";
    return fetch(`${API_BASE}/api/signals/${encodeURIComponent(symbol)}${qs}`).then(json<Signal[]>);
  },
};
