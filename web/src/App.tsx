import { useEffect, useMemo, useState } from "react";
import { api } from "./api";
import { BacktestPanel } from "./BacktestPanel";
import { ChartView } from "./ChartView";
import { Controls } from "./Controls";
import { Sidebar } from "./Sidebar";
import { SignalsLog } from "./SignalsLog";
import { StrategyPanel } from "./StrategyPanel";
import { emaPeriodsFromConfigs } from "./strategies";
import { useMarketHub } from "./signalr";
import type { StrategyConfig, Ticker } from "./types";

// Persisted display preferences (analysis layer — never touches ingestion).
function usePersisted<T>(key: string, initial: T): [T, (v: T) => void] {
  const [value, setValue] = useState<T>(() => {
    const raw = localStorage.getItem(key);
    return raw ? (JSON.parse(raw) as T) : initial;
  });
  useEffect(() => localStorage.setItem(key, JSON.stringify(value)), [key, value]);
  return [value, setValue];
}

type Tab = "strategies" | "backtest" | "signals";

export function App() {
  const hub = useMarketHub();
  const [tickers, setTickers] = useState<Ticker[]>([]);
  const [selected, setSelected] = useState<string | null>(null);
  const [configs, setConfigs] = useState<StrategyConfig[]>([]);
  const [tab, setTab] = useState<Tab>("strategies");

  const [intervalSec, setIntervalSec] = usePersisted("orb.interval", 60);
  const [orbWindowMin, setOrbWindowMin] = usePersisted("orb.window", 15);
  const [orbEnabled, setOrbEnabled] = usePersisted("orb.enabled", true);

  useEffect(() => {
    api.getTickers().then((t) => {
      setTickers(t);
      setSelected((cur) => cur ?? t[0]?.symbol ?? null);
    });
  }, []);

  // Load the selected symbol's strategy config (drives the EMA overlay too).
  useEffect(() => {
    if (!selected) {
      setConfigs([]);
      return;
    }
    let active = true;
    api.getStrategies(selected).then(
      (c) => active && setConfigs(c),
      () => active && setConfigs([]),
    );
    return () => {
      active = false;
    };
  }, [selected]);

  const emaPeriods = useMemo(() => emaPeriodsFromConfigs(configs), [configs]);

  const addTicker = async (symbol: string) => {
    const created = await api.addTicker(symbol);
    setTickers((prev) => [...prev, created].sort((a, b) => a.symbol.localeCompare(b.symbol)));
    setSelected(created.symbol);
  };

  const removeTicker = async (symbol: string) => {
    await api.removeTicker(symbol);
    setTickers((prev) => {
      const next = prev.filter((t) => t.symbol !== symbol);
      setSelected((cur) => (cur === symbol ? next[0]?.symbol ?? null : cur));
      return next;
    });
  };

  return (
    <div className="app">
      <Sidebar
        tickers={tickers}
        selected={selected}
        onSelect={setSelected}
        onAdd={addTicker}
        onRemove={removeTicker}
      />

      <main className="main">
        <Controls
          intervalSec={intervalSec}
          orbWindowMin={orbWindowMin}
          orbEnabled={orbEnabled}
          onIntervalChange={setIntervalSec}
          onOrbWindowChange={setOrbWindowMin}
          onOrbToggle={setOrbEnabled}
        />
        <div className="chart">
          {selected && hub ? (
            <ChartView
              key={selected}
              symbol={selected}
              hub={hub}
              intervalSec={intervalSec}
              orbWindowMin={orbWindowMin}
              orbEnabled={orbEnabled}
              emaPeriods={emaPeriods}
            />
          ) : (
            <div className="placeholder">
              {hub ? "Add or select a ticker to chart." : "Connecting to market feed…"}
            </div>
          )}
        </div>
      </main>

      {selected && hub && (
        <aside className="rightpane">
          <nav className="tabs">
            <button className={tab === "strategies" ? "active" : ""} onClick={() => setTab("strategies")}>
              Strategies
            </button>
            <button className={tab === "backtest" ? "active" : ""} onClick={() => setTab("backtest")}>
              Backtest
            </button>
            <button className={tab === "signals" ? "active" : ""} onClick={() => setTab("signals")}>
              Signals
            </button>
          </nav>

          <div className="tab-body">
            {tab === "strategies" && (
              <StrategyPanel symbol={selected} configs={configs} onSaved={setConfigs} />
            )}
            {tab === "backtest" && <BacktestPanel symbol={selected} configs={configs} />}
            {tab === "signals" && <SignalsLog symbol={selected} hub={hub} />}
          </div>
        </aside>
      )}
    </div>
  );
}
