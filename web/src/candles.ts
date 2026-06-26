import type { Candle } from "./types";

// --- Display-interval resampling -------------------------------------------

/** Floor a unix-seconds time to the start of its interval bucket. */
export function bucketStart(timeSec: number, intervalSec: number): number {
  return timeSec - (timeSec % intervalSec);
}

/**
 * Aggregate canonical 1-minute candles into the chosen display interval.
 * Input must be sorted ascending by time. Returns a new sorted array.
 */
export function resample(oneMin: Candle[], intervalSec: number): Candle[] {
  if (intervalSec <= 60) return oneMin;

  const out: Candle[] = [];
  let cur: Candle | null = null;

  for (const c of oneMin) {
    const start = bucketStart(c.time, intervalSec);
    if (!cur || cur.time !== start) {
      cur = { time: start, open: c.open, high: c.high, low: c.low, close: c.close, volume: c.volume };
      out.push(cur);
    } else {
      cur.high = Math.max(cur.high, c.high);
      cur.low = Math.min(cur.low, c.low);
      cur.close = c.close;
      cur.volume += c.volume;
    }
  }
  return out;
}

/** Aggregate the 1-minute candles that fall inside a single display bucket. */
export function aggregateBucket(oneMin: Map<number, Candle>, start: number, intervalSec: number): Candle | null {
  let agg: Candle | null = null;
  for (let t = start; t < start + intervalSec; t += 60) {
    const c = oneMin.get(t);
    if (!c) continue;
    if (!agg) {
      agg = { time: start, open: c.open, high: c.high, low: c.low, close: c.close, volume: c.volume };
    } else {
      agg.high = Math.max(agg.high, c.high);
      agg.low = Math.min(agg.low, c.low);
      agg.close = c.close;
      agg.volume += c.volume;
    }
  }
  return agg;
}

// --- EMA (display overlay) -------------------------------------------------

export interface LinePoint {
  time: number;
  value: number;
}

/**
 * EMA line over a candle series, for chart display. Seeded with the first close,
 * matching the backend's incremental EMA. This is a visual aid computed on the
 * shown (resampled) series — the backend remains the source of truth for signals.
 */
export function emaLine(candles: Candle[], period: number): LinePoint[] {
  const k = 2 / (period + 1);
  const out: LinePoint[] = [];
  let prev: number | null = null;
  for (const c of candles) {
    prev = prev === null ? c.close : c.close * k + prev * (1 - k);
    out.push({ time: c.time, value: prev });
  }
  return out;
}

// --- ORB (Opening Range Breakout) ------------------------------------------

const SESSION_OPEN_MINUTES = 9 * 60 + 30; // 09:30 ET

interface EtParts {
  date: string; // YYYY-MM-DD in ET
  minutesOfDay: number;
}

const etFormatter = new Intl.DateTimeFormat("en-US", {
  timeZone: "America/New_York",
  year: "numeric",
  month: "2-digit",
  day: "2-digit",
  hour: "2-digit",
  minute: "2-digit",
  hour12: false,
});

function etParts(timeSec: number): EtParts {
  const parts = etFormatter.formatToParts(new Date(timeSec * 1000));
  const get = (t: string) => parts.find((p) => p.type === t)?.value ?? "00";
  let hour = parseInt(get("hour"), 10);
  if (hour === 24) hour = 0; // Intl can emit "24" for midnight
  const minute = parseInt(get("minute"), 10);
  return {
    date: `${get("year")}-${get("month")}-${get("day")}`,
    minutesOfDay: hour * 60 + minute,
  };
}

export interface OrbRange {
  high: number;
  low: number;
  date: string;
}

/**
 * Computes the opening range (high/low of the first `orbWindowMin` minutes after
 * the 09:30 ET open) for the most recent session present in the data. Pure
 * analysis over canonical 1-minute candles — independent of the display interval.
 */
export function computeOrb(oneMin: Candle[], orbWindowMin: number): OrbRange | null {
  if (oneMin.length === 0) return null;

  // Most recent ET session date in the data.
  const latestDate = etParts(oneMin[oneMin.length - 1].time).date;

  let high = -Infinity;
  let low = Infinity;
  for (const c of oneMin) {
    const p = etParts(c.time);
    if (p.date !== latestDate) continue;
    if (p.minutesOfDay < SESSION_OPEN_MINUTES) continue;
    if (p.minutesOfDay >= SESSION_OPEN_MINUTES + orbWindowMin) continue;
    high = Math.max(high, c.high);
    low = Math.min(low, c.low);
  }

  if (high === -Infinity) return null;
  return { high, low, date: latestDate };
}
