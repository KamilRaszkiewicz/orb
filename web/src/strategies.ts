import type { EmaCrossParams, OrbParams, StrategyConfig, StrategyType } from "./types";

export const STRATEGY_LABELS: Record<StrategyType, string> = {
  ORB: "Opening Range Breakout",
  EMACROSS: "EMA Crossover",
};

export const defaultOrbParams = (): OrbParams => ({
  WindowMinutes: 15,
  Direction: "Both",
  EmaFilterPeriod: null,
  OneShotPerSession: true,
});

export const defaultEmaCrossParams = (): EmaCrossParams => ({
  FastPeriod: 9,
  SlowPeriod: 21,
});

export function defaultConfig(type: StrategyType): StrategyConfig {
  const params = type === "ORB" ? defaultOrbParams() : defaultEmaCrossParams();
  return { strategyType: type, enabled: true, paramsJson: JSON.stringify(params) };
}

export function parseOrb(json: string): OrbParams {
  return { ...defaultOrbParams(), ...safeParse(json) };
}

export function parseEmaCross(json: string): EmaCrossParams {
  return { ...defaultEmaCrossParams(), ...safeParse(json) };
}

/** EMA periods used by the configured strategies, for the chart overlay. */
export function emaPeriodsFromConfigs(configs: StrategyConfig[]): number[] {
  const periods = new Set<number>();
  for (const c of configs) {
    if (!c.enabled) continue;
    if (c.strategyType === "ORB") {
      const p = parseOrb(c.paramsJson).EmaFilterPeriod;
      if (p && p > 0) periods.add(p);
    } else if (c.strategyType === "EMACROSS") {
      const { FastPeriod, SlowPeriod } = parseEmaCross(c.paramsJson);
      periods.add(FastPeriod);
      periods.add(SlowPeriod);
    }
  }
  return [...periods].sort((a, b) => a - b);
}

function safeParse(json: string): Record<string, unknown> {
  try {
    return JSON.parse(json) as Record<string, unknown>;
  } catch {
    return {};
  }
}
