interface Props {
  intervalSec: number;
  orbWindowMin: number;
  orbEnabled: boolean;
  onIntervalChange: (sec: number) => void;
  onOrbWindowChange: (min: number) => void;
  onOrbToggle: (enabled: boolean) => void;
}

const INTERVALS: { label: string; sec: number }[] = [
  { label: "1m", sec: 60 },
  { label: "2m", sec: 120 },
  { label: "5m", sec: 300 },
  { label: "15m", sec: 900 },
];

const ORB_WINDOWS = [5, 15, 30, 60];

export function Controls({
  intervalSec,
  orbWindowMin,
  orbEnabled,
  onIntervalChange,
  onOrbWindowChange,
  onOrbToggle,
}: Props) {
  return (
    <div className="controls">
      <div className="group">
        <span className="label">Interval</span>
        {INTERVALS.map((i) => (
          <button
            key={i.sec}
            className={i.sec === intervalSec ? "active" : ""}
            onClick={() => onIntervalChange(i.sec)}
          >
            {i.label}
          </button>
        ))}
      </div>

      <div className="group">
        <label className="label">
          <input type="checkbox" checked={orbEnabled} onChange={(e) => onOrbToggle(e.target.checked)} />
          ORB
        </label>
        <select
          value={orbWindowMin}
          disabled={!orbEnabled}
          onChange={(e) => onOrbWindowChange(Number(e.target.value))}
        >
          {ORB_WINDOWS.map((w) => (
            <option key={w} value={w}>
              {w} min
            </option>
          ))}
        </select>
        <span className="hint">opening range from 09:30 ET</span>
      </div>
    </div>
  );
}
