import { useEffect, useState } from "react";
import { api } from "./api";
import { STRATEGY_LABELS } from "./strategies";
import type { BacktestReport, StrategyConfig } from "./types";

interface Props {
  symbol: string;
  configs: StrategyConfig[];
}

const fmtTime = (sec: number) => new Date(sec * 1000).toLocaleString();

export function BacktestPanel({ symbol, configs }: Props) {
  const [index, setIndex] = useState(0);
  const [fromDate, setFromDate] = useState("");
  const [report, setReport] = useState<BacktestReport | null>(null);
  const [running, setRunning] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    setIndex(0);
    setReport(null);
  }, [symbol]);

  const run = async () => {
    const cfg = configs[index];
    if (!cfg) {
      setError("Configure a strategy first (Strategies tab).");
      return;
    }
    setRunning(true);
    setError(null);
    try {
      const fromSec = fromDate ? Math.floor(new Date(fromDate).getTime() / 1000) : undefined;
      setReport(
        await api.runBacktest({
          symbol,
          strategyType: cfg.strategyType,
          paramsJson: cfg.paramsJson,
          fromSec,
        }),
      );
    } catch (e) {
      setError(e instanceof Error ? e.message : "Backtest failed");
    } finally {
      setRunning(false);
    }
  };

  return (
    <div className="panel">
      <div className="panel-head">
        <span>Backtest · {symbol}</span>
        <button className="primary" onClick={run} disabled={running}>
          {running ? "Running…" : "Run"}
        </button>
      </div>

      <div className="fields">
        <label>
          Strategy
          <select value={index} onChange={(e) => setIndex(Number(e.target.value))}>
            {configs.length === 0 && <option value={0}>— none configured —</option>}
            {configs.map((c, i) => (
              <option key={i} value={i}>
                {STRATEGY_LABELS[c.strategyType]} {c.enabled ? "" : "(off)"}
              </option>
            ))}
          </select>
        </label>
        <label>
          From
          <input type="date" value={fromDate} onChange={(e) => setFromDate(e.target.value)} />
        </label>
      </div>

      {error && <p className="error">{error}</p>}

      {report && (
        <>
          <div className="report-summary">
            <Stat label="Trades" value={String(report.trades)} />
            <Stat label="Win rate" value={`${report.winRatePct.toFixed(1)}%`} />
            <Stat
              label="Total return"
              value={`${report.totalReturnPct >= 0 ? "+" : ""}${report.totalReturnPct.toFixed(2)}%`}
              positive={report.totalReturnPct >= 0}
            />
          </div>

          <table className="trades">
            <thead>
              <tr>
                <th>Dir</th>
                <th>Entry</th>
                <th>Exit</th>
                <th>P&amp;L</th>
              </tr>
            </thead>
            <tbody>
              {report.tradeList.map((t, i) => (
                <tr key={i}>
                  <td>{t.direction}</td>
                  <td>
                    {fmtTime(t.entryTime)} @ {t.entryPrice.toFixed(2)}
                  </td>
                  <td>
                    {fmtTime(t.exitTime)} @ {t.exitPrice.toFixed(2)}
                  </td>
                  <td className={t.pnlPct >= 0 ? "pos" : "neg"}>
                    {t.pnlPct >= 0 ? "+" : ""}
                    {t.pnlPct.toFixed(2)}%
                  </td>
                </tr>
              ))}
              {report.tradeList.length === 0 && (
                <tr>
                  <td colSpan={4} className="muted">
                    No trades in range (need locally-aggregated history).
                  </td>
                </tr>
              )}
            </tbody>
          </table>
        </>
      )}
    </div>
  );
}

function Stat({ label, value, positive }: { label: string; value: string; positive?: boolean }) {
  return (
    <div className="stat">
      <span className="stat-label">{label}</span>
      <span className={`stat-value ${positive === undefined ? "" : positive ? "pos" : "neg"}`}>{value}</span>
    </div>
  );
}
