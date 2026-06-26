import { useEffect, useRef, useState } from "react";
import { api } from "./api";
import type { SearchResult, Ticker } from "./types";

interface Props {
  tickers: Ticker[];
  selected: string | null;
  onSelect: (symbol: string) => void;
  onAdd: (symbol: string) => Promise<void>;
  onRemove: (symbol: string) => void;
}

export function Sidebar({ tickers, selected, onSelect, onAdd, onRemove }: Props) {
  const [query, setQuery] = useState("");
  const [results, setResults] = useState<SearchResult[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const debounce = useRef<number | undefined>(undefined);

  useEffect(() => {
    window.clearTimeout(debounce.current);
    if (query.trim().length < 1) {
      setResults([]);
      return;
    }
    debounce.current = window.setTimeout(async () => {
      try {
        setResults(await api.searchSymbols(query.trim()));
      } catch {
        setResults([]);
      }
    }, 300);
    return () => window.clearTimeout(debounce.current);
  }, [query]);

  const add = async (symbol: string) => {
    setBusy(true);
    setError(null);
    try {
      await onAdd(symbol);
      setQuery("");
      setResults([]);
    } catch (e) {
      setError(e instanceof Error ? e.message : "Failed to add ticker");
    } finally {
      setBusy(false);
    }
  };

  return (
    <aside className="sidebar">
      <h1>ORB</h1>

      <div className="search">
        <input
          placeholder="Search symbol (e.g. AAPL)"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          disabled={busy}
        />
        {results.length > 0 && (
          <ul className="results">
            {results.slice(0, 12).map((r) => (
              <li key={r.symbol} onClick={() => add(r.symbol)}>
                <span className="sym">{r.symbol}</span>
                <span className="desc">{r.description}</span>
              </li>
            ))}
          </ul>
        )}
        {error && <p className="error">{error}</p>}
      </div>

      <h2>Watchlist</h2>
      <ul className="watchlist">
        {tickers.map((t) => (
          <li
            key={t.symbol}
            className={t.symbol === selected ? "active" : ""}
            onClick={() => onSelect(t.symbol)}
          >
            <div className="info">
              <span className="sym">{t.symbol}</span>
              <span className="desc">{t.description || t.symbol}</span>
              <span className="exch">{t.exchange}</span>
            </div>
            <button
              className="remove"
              title="Remove"
              onClick={(e) => {
                e.stopPropagation();
                onRemove(t.symbol);
              }}
            >
              ×
            </button>
          </li>
        ))}
        {tickers.length === 0 && <li className="empty">No tickers yet — search above.</li>}
      </ul>
    </aside>
  );
}
