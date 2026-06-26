// Shared shapes mirroring the backend DTOs. The frontend only ever talks to the
// Orb backend — never to Finnhub directly.

export interface Ticker {
  symbol: string;
  description: string;
  exchange: string;
  currency: string;
}

export interface SearchResult {
  symbol: string;
  description: string;
  type: string;
}

/** A canonical OHLCV candle. `time` is unix seconds (UTC). */
export interface Candle {
  time: number;
  open: number;
  high: number;
  low: number;
  close: number;
  volume: number;
}

/** Live candle pushed over SignalR (1-minute granularity, forming or closed). */
export interface LiveCandle extends Candle {
  symbol: string;
  closed: boolean;
}

// --- Strategies / signals ---

export type SignalKind = "EnterLong" | "EnterShort" | "ExitLong" | "ExitShort";

/** A strategy signal. `time` is unix seconds. */
export interface Signal {
  symbol?: string;
  time: number;
  kind: SignalKind;
  price: number;
  strategy: string;
  reason: string;
}

export type StrategyType = "ORB" | "EMACROSS";

/** As stored/sent: params are an opaque JSON string the backend owns. */
export interface StrategyConfig {
  strategyType: StrategyType;
  enabled: boolean;
  paramsJson: string;
}

export interface OrbParams {
  WindowMinutes: number;
  Direction: "Both" | "Long" | "Short";
  EmaFilterPeriod: number | null;
  OneShotPerSession: boolean;
}

export interface EmaCrossParams {
  FastPeriod: number;
  SlowPeriod: number;
}

export interface BacktestTrade {
  entryTime: number;
  entryPrice: number;
  exitTime: number;
  exitPrice: number;
  direction: string;
  pnlPct: number;
}

export interface BacktestReport {
  trades: number;
  wins: number;
  winRatePct: number;
  totalReturnPct: number;
  tradeList: BacktestTrade[];
  signals: Signal[];
}

export interface BacktestRequest {
  symbol: string;
  strategyType: StrategyType;
  paramsJson: string;
  fromSec?: number;
  toSec?: number;
}
