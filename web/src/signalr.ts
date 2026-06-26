import {
  HubConnection,
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel,
} from "@microsoft/signalr";
import { useEffect, useRef, useState } from "react";
import { API_BASE } from "./api";
import type { LiveCandle, Signal } from "./types";

export type CandleHandler = (candle: LiveCandle) => void;
export type SignalHandler = (signal: Signal) => void;

/**
 * Thin wrapper over the SignalR connection to the market hub. Keeps a single
 * connection and routes incoming `Candle` events to per-symbol handlers, so the
 * UI layer stays decoupled from transport details.
 */
export class MarketHubClient {
  private connection: HubConnection;
  private handlers = new Map<string, Set<CandleHandler>>();
  private signalHandlers = new Map<string, Set<SignalHandler>>();

  constructor() {
    this.connection = new HubConnectionBuilder()
      .withUrl(`${API_BASE}/hubs/market`)
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    this.connection.on("Candle", (candle: LiveCandle) => {
      this.handlers.get(candle.symbol)?.forEach((h) => h(candle));
    });

    this.connection.on("Signal", (signal: Signal) => {
      if (signal.symbol) this.signalHandlers.get(signal.symbol)?.forEach((h) => h(signal));
    });

    // Re-join groups after an automatic reconnect.
    this.connection.onreconnected(() => {
      for (const symbol of this.handlers.keys()) {
        void this.connection.invoke("Subscribe", symbol);
      }
    });
  }

  async start(): Promise<void> {
    if (this.connection.state === HubConnectionState.Disconnected) {
      await this.connection.start();
    }
  }

  async subscribe(symbol: string, handler: CandleHandler): Promise<void> {
    let set = this.handlers.get(symbol);
    if (!set) {
      set = new Set();
      this.handlers.set(symbol, set);
      if (this.connection.state === HubConnectionState.Connected) {
        await this.connection.invoke("Subscribe", symbol);
      }
    }
    set.add(handler);
  }

  async unsubscribe(symbol: string, handler: CandleHandler): Promise<void> {
    const set = this.handlers.get(symbol);
    if (!set) return;
    set.delete(handler);
    if (set.size === 0) {
      this.handlers.delete(symbol);
      if (this.connection.state === HubConnectionState.Connected) {
        await this.connection.invoke("Unsubscribe", symbol);
      }
    }
  }

  // Signals arrive on the same per-symbol group already joined for candles, so
  // registering/removing a handler is purely local.
  onSignal(symbol: string, handler: SignalHandler): void {
    let set = this.signalHandlers.get(symbol);
    if (!set) {
      set = new Set();
      this.signalHandlers.set(symbol, set);
    }
    set.add(handler);
  }

  offSignal(symbol: string, handler: SignalHandler): void {
    const set = this.signalHandlers.get(symbol);
    if (!set) return;
    set.delete(handler);
    if (set.size === 0) this.signalHandlers.delete(symbol);
  }
}

/** Provides a started MarketHubClient for the app lifetime. */
export function useMarketHub(): MarketHubClient | null {
  const ref = useRef<MarketHubClient | null>(null);
  const [ready, setReady] = useState(false);

  useEffect(() => {
    const client = new MarketHubClient();
    ref.current = client;
    client.start().then(
      () => setReady(true),
      (err) => console.error("SignalR connection failed", err),
    );
  }, []);

  return ready ? ref.current : null;
}
