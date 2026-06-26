import { useEffect, useState } from "react";
import { api } from "./api";
import type { MarketHubClient } from "./signalr";
import type { Signal } from "./types";

interface Props {
  symbol: string;
  hub: MarketHubClient;
}

const fmtTime = (sec: number) => new Date(sec * 1000).toLocaleString();
const isEntry = (kind: string) => kind.startsWith("Enter");
const isLong = (kind: string) => kind.endsWith("Long");

export function SignalsLog({ symbol, hub }: Props) {
  const [signals, setSignals] = useState<Signal[]>([]);

  useEffect(() => {
    let active = true;
    api.getSignals(symbol).then(
      (history) => active && setSignals([...history].reverse()),
      () => {},
    );

    const onSignal = (s: Signal) => setSignals((prev) => [s, ...prev]);
    hub.onSignal(symbol, onSignal);
    return () => {
      active = false;
      hub.offSignal(symbol, onSignal);
    };
  }, [symbol, hub]);

  return (
    <div className="panel">
      <div className="panel-head">
        <span>Signal log · {symbol}</span>
      </div>
      {signals.length === 0 && <p className="muted">No signals yet.</p>}
      <ul className="signal-list">
        {signals.map((s, i) => (
          <li key={i}>
            <span className={`badge ${isEntry(s.kind) ? "entry" : "exit"} ${isLong(s.kind) ? "long" : "short"}`}>
              {s.kind}
            </span>
            <div className="signal-body">
              <div className="signal-top">
                <span>{s.strategy}</span>
                <span className="price">{s.price.toFixed(2)}</span>
              </div>
              <div className="signal-meta">
                <span>{fmtTime(s.time)}</span>
                <span className="reason">{s.reason}</span>
              </div>
            </div>
          </li>
        ))}
      </ul>
    </div>
  );
}
