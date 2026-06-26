import {
  CandlestickSeriesPartialOptions,
  createChart,
  IChartApi,
  IPriceLine,
  ISeriesApi,
  LineStyle,
  SeriesMarker,
  Time,
  UTCTimestamp,
} from "lightweight-charts";
import { useEffect, useRef } from "react";
import { api } from "./api";
import { aggregateBucket, bucketStart, computeOrb, emaLine, resample } from "./candles";
import type { MarketHubClient } from "./signalr";
import type { Candle, LiveCandle, Signal } from "./types";

interface Props {
  symbol: string;
  hub: MarketHubClient;
  intervalSec: number;
  orbWindowMin: number;
  orbEnabled: boolean;
  /** EMA periods to overlay (derived from the symbol's strategy config). */
  emaPeriods: number[];
}

const UP = "#26a69a";
const DOWN = "#ef5350";
const EMA_COLORS = ["#42a5f5", "#ab47bc", "#ffa726", "#66bb6a"];

const candleOptions: CandlestickSeriesPartialOptions = {
  upColor: UP,
  downColor: DOWN,
  borderVisible: false,
  wickUpColor: UP,
  wickDownColor: DOWN,
};

function toMarker(s: Signal, intervalSec: number): SeriesMarker<Time> {
  const time = bucketStart(s.time, intervalSec) as UTCTimestamp;
  switch (s.kind) {
    case "EnterLong":
      return { time, position: "belowBar", color: UP, shape: "arrowUp", text: "L" };
    case "EnterShort":
      return { time, position: "aboveBar", color: DOWN, shape: "arrowDown", text: "S" };
    case "ExitLong":
      return { time, position: "aboveBar", color: "#9aa0a6", shape: "circle", text: "x" };
    case "ExitShort":
      return { time, position: "belowBar", color: "#9aa0a6", shape: "circle", text: "x" };
  }
}

export function ChartView({ symbol, hub, intervalSec, orbWindowMin, orbEnabled, emaPeriods }: Props) {
  const containerRef = useRef<HTMLDivElement>(null);
  const oneMinRef = useRef<Map<number, Candle>>(new Map());
  const candleSeriesRef = useRef<ISeriesApi<"Candlestick"> | null>(null);
  const orbLinesRef = useRef<IPriceLine[]>([]);

  const emaKey = emaPeriods.join(",");

  // Chart lifecycle: rebuilt on symbol / interval / EMA-set change.
  useEffect(() => {
    const container = containerRef.current;
    if (!container) return;

    const chart: IChartApi = createChart(container, {
      autoSize: true,
      layout: { background: { color: "#0e1117" }, textColor: "#d1d4dc" },
      grid: { vertLines: { color: "#1c2230" }, horzLines: { color: "#1c2230" } },
      timeScale: { timeVisible: true, secondsVisible: false, borderColor: "#2a2e39" },
      rightPriceScale: { borderColor: "#2a2e39" },
    });

    const candleSeries = chart.addCandlestickSeries(candleOptions);
    const volumeSeries = chart.addHistogramSeries({
      priceFormat: { type: "volume" },
      priceScaleId: "vol",
    });
    chart.priceScale("vol").applyOptions({ scaleMargins: { top: 0.82, bottom: 0 } });

    const emaSeries = emaPeriods.map((p, i) =>
      chart.addLineSeries({
        color: EMA_COLORS[i % EMA_COLORS.length],
        lineWidth: 1,
        priceLineVisible: false,
        lastValueVisible: false,
        title: `EMA${p}`,
      }),
    );

    candleSeriesRef.current = candleSeries;
    const oneMin = new Map<number, Candle>();
    oneMinRef.current = oneMin;
    const signals: Signal[] = [];

    let disposed = false;

    const applyMarkers = () => {
      candleSeries.setMarkers(
        signals
          .map((s) => toMarker(s, intervalSec))
          .sort((a, b) => (a.time as number) - (b.time as number)),
      );
    };

    const redraw = () => {
      const sorted = [...oneMin.values()].sort((a, b) => a.time - b.time);
      const display = resample(sorted, intervalSec);
      candleSeries.setData(
        display.map((c) => ({ time: c.time as UTCTimestamp, open: c.open, high: c.high, low: c.low, close: c.close })),
      );
      volumeSeries.setData(
        display.map((c) => ({
          time: c.time as UTCTimestamp,
          value: c.volume,
          color: c.close >= c.open ? UP : DOWN,
        })),
      );
      emaSeries.forEach((series, i) =>
        series.setData(emaLine(display, emaPeriods[i]).map((p) => ({ time: p.time as UTCTimestamp, value: p.value }))),
      );
      drawOrb(sorted);
    };

    const drawOrb = (sorted: Candle[]) => {
      for (const line of orbLinesRef.current) candleSeries.removePriceLine(line);
      orbLinesRef.current = [];
      if (!orbEnabled) return;

      const orb = computeOrb(sorted, orbWindowMin);
      if (!orb) return;
      const mk = (price: number, title: string) =>
        candleSeries.createPriceLine({
          price,
          color: "#f0b90b",
          lineWidth: 1,
          lineStyle: LineStyle.Dashed,
          axisLabelVisible: true,
          title,
        });
      orbLinesRef.current = [mk(orb.high, `ORB H ${orbWindowMin}m`), mk(orb.low, `ORB L ${orbWindowMin}m`)];
    };

    // Live candle: merge the 1-minute bar into the current display bucket.
    const onCandle = (live: LiveCandle) => {
      if (disposed) return;
      oneMin.set(live.time, { time: live.time, open: live.open, high: live.high, low: live.low, close: live.close, volume: live.volume });

      const start = bucketStart(live.time, intervalSec);
      const agg = aggregateBucket(oneMin, start, intervalSec);
      if (!agg) return;
      candleSeries.update({ time: agg.time as UTCTimestamp, open: agg.open, high: agg.high, low: agg.low, close: agg.close });
      volumeSeries.update({ time: agg.time as UTCTimestamp, value: agg.volume, color: agg.close >= agg.open ? UP : DOWN });

      if (live.closed) {
        const sorted = [...oneMin.values()].sort((a, b) => a.time - b.time);
        const disp = resample(sorted, intervalSec);
        emaSeries.forEach((series, i) => {
          const pts = emaLine(disp, emaPeriods[i]);
          const lastPt = pts[pts.length - 1];
          if (lastPt) series.update({ time: lastPt.time as UTCTimestamp, value: lastPt.value });
        });
        drawOrb(sorted);
      }
    };

    // Live signal: append marker.
    const onSignal = (s: Signal) => {
      if (disposed) return;
      signals.push(s);
      applyMarkers();
    };

    // Load history + signal log, then go live.
    Promise.all([api.getCandles(symbol), api.getSignals(symbol)])
      .then(([history, historySignals]) => {
        if (disposed) return;
        for (const c of history) oneMin.set(c.time, c);
        signals.push(...historySignals);
        redraw();
        applyMarkers();
        chart.timeScale().fitContent();
      })
      .catch((err) => console.error(`Failed to load data for ${symbol}`, err));

    void hub.subscribe(symbol, onCandle);
    hub.onSignal(symbol, onSignal);

    return () => {
      disposed = true;
      void hub.unsubscribe(symbol, onCandle);
      hub.offSignal(symbol, onSignal);
      chart.remove();
      candleSeriesRef.current = null;
      orbLinesRef.current = [];
    };
    // ORB settings handled in the effect below to avoid a full rebuild.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [symbol, intervalSec, hub, emaKey]);

  // Redraw ORB lines when ORB settings change, without rebuilding the chart.
  useEffect(() => {
    const series = candleSeriesRef.current;
    if (!series) return;
    for (const line of orbLinesRef.current) series.removePriceLine(line);
    orbLinesRef.current = [];
    if (!orbEnabled) return;

    const sorted = [...oneMinRef.current.values()].sort((a, b) => a.time - b.time);
    const orb = computeOrb(sorted, orbWindowMin);
    if (!orb) return;
    const mk = (price: number, title: string) =>
      series.createPriceLine({
        price,
        color: "#f0b90b",
        lineWidth: 1,
        lineStyle: LineStyle.Dashed,
        axisLabelVisible: true,
        title,
      });
    orbLinesRef.current = [mk(orb.high, `ORB H ${orbWindowMin}m`), mk(orb.low, `ORB L ${orbWindowMin}m`)];
  }, [orbEnabled, orbWindowMin]);

  return <div ref={containerRef} style={{ width: "100%", height: "100%" }} />;
}
