import { useEffect, useState } from "react";
import { api } from "./api";
import {
  defaultConfig,
  parseEmaCross,
  parseOrb,
  STRATEGY_LABELS,
} from "./strategies";
import type { StrategyConfig, StrategyType } from "./types";

interface Props {
  symbol: string;
  configs: StrategyConfig[];
  onSaved: (configs: StrategyConfig[]) => void;
}

export function StrategyPanel({ symbol, configs, onSaved }: Props) {
  const [draft, setDraft] = useState<StrategyConfig[]>(configs);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => setDraft(configs), [configs]);

  const update = (i: number, patch: Partial<StrategyConfig>) =>
    setDraft((d) => d.map((c, idx) => (idx === i ? { ...c, ...patch } : c)));

  const updateParams = (i: number, params: object) =>
    update(i, { paramsJson: JSON.stringify(params) });

  const add = (type: StrategyType) => setDraft((d) => [...d, defaultConfig(type)]);
  const remove = (i: number) => setDraft((d) => d.filter((_, idx) => idx !== i));

  const save = async () => {
    setSaving(true);
    setError(null);
    try {
      await api.saveStrategies(symbol, draft);
      onSaved(draft);
    } catch (e) {
      setError(e instanceof Error ? e.message : "Save failed");
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="panel">
      <div className="panel-head">
        <span>Strategies · {symbol}</span>
        <button className="primary" onClick={save} disabled={saving}>
          {saving ? "Saving…" : "Save"}
        </button>
      </div>

      {draft.length === 0 && <p className="muted">No strategies. Add one below.</p>}

      {draft.map((c, i) => (
        <div className="strategy-card" key={i}>
          <div className="strategy-card-head">
            <label>
              <input
                type="checkbox"
                checked={c.enabled}
                onChange={(e) => update(i, { enabled: e.target.checked })}
              />
              {STRATEGY_LABELS[c.strategyType]}
            </label>
            <button className="remove" onClick={() => remove(i)}>
              ×
            </button>
          </div>

          {c.strategyType === "ORB" ? (
            <OrbFields json={c.paramsJson} onChange={(p) => updateParams(i, p)} />
          ) : (
            <EmaFields json={c.paramsJson} onChange={(p) => updateParams(i, p)} />
          )}
        </div>
      ))}

      <div className="add-row">
        <button onClick={() => add("ORB")}>+ ORB</button>
        <button onClick={() => add("EMACROSS")}>+ EMA cross</button>
      </div>
      {error && <p className="error">{error}</p>}
    </div>
  );
}

function OrbFields({ json, onChange }: { json: string; onChange: (p: object) => void }) {
  const p = parseOrb(json);
  return (
    <div className="fields">
      <label>
        Window (min)
        <input
          type="number"
          min={1}
          value={p.WindowMinutes}
          onChange={(e) => onChange({ ...p, WindowMinutes: Number(e.target.value) })}
        />
      </label>
      <label>
        Direction
        <select value={p.Direction} onChange={(e) => onChange({ ...p, Direction: e.target.value })}>
          <option value="Both">Both</option>
          <option value="Long">Long</option>
          <option value="Short">Short</option>
        </select>
      </label>
      <label>
        EMA filter
        <input
          type="number"
          min={0}
          placeholder="off"
          value={p.EmaFilterPeriod ?? ""}
          onChange={(e) =>
            onChange({ ...p, EmaFilterPeriod: e.target.value ? Number(e.target.value) : null })
          }
        />
      </label>
      <label className="check">
        <input
          type="checkbox"
          checked={p.OneShotPerSession}
          onChange={(e) => onChange({ ...p, OneShotPerSession: e.target.checked })}
        />
        One shot / session
      </label>
    </div>
  );
}

function EmaFields({ json, onChange }: { json: string; onChange: (p: object) => void }) {
  const p = parseEmaCross(json);
  return (
    <div className="fields">
      <label>
        Fast
        <input
          type="number"
          min={1}
          value={p.FastPeriod}
          onChange={(e) => onChange({ ...p, FastPeriod: Number(e.target.value) })}
        />
      </label>
      <label>
        Slow
        <input
          type="number"
          min={1}
          value={p.SlowPeriod}
          onChange={(e) => onChange({ ...p, SlowPeriod: Number(e.target.value) })}
        />
      </label>
    </div>
  );
}
