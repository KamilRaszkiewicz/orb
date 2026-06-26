using System.Collections.Concurrent;
using Orb.Server.Ingestion;
using Orb.Server.Storage;

namespace Orb.Server.Analysis;

/// <summary>
/// Holds the live strategy instances per symbol and runs them as candles close.
/// Built from the per-ticker <see cref="StrategyConfigEntity"/> rows; rebuilt for
/// a symbol whenever its configuration changes. Candles arrive serially from the
/// ingestion channel consumer, while reloads come from API threads, so the
/// per-symbol arrays are swapped atomically via a concurrent dictionary.
/// </summary>
public sealed class StrategyEngine(IStrategyConfigRepository configs, ILogger<StrategyEngine> logger)
{
    private readonly ConcurrentDictionary<string, IStrategy[]> _bySymbol = new(StringComparer.OrdinalIgnoreCase);

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        foreach (var group in (await configs.GetAllAsync(ct)).GroupBy(c => c.Symbol, StringComparer.OrdinalIgnoreCase))
            _bySymbol[group.Key] = Build(group);
    }

    /// <summary>Rebuild a symbol's strategies after its config changed (resets state).</summary>
    public async Task ReloadAsync(string symbol, CancellationToken ct = default)
    {
        var list = await configs.GetForSymbolAsync(symbol, ct);
        _bySymbol[symbol] = Build(list);
    }

    public void Remove(string symbol) => _bySymbol.TryRemove(symbol, out _);

    public IReadOnlyList<Signal> OnClosedCandle(Candle candle)
    {
        if (!_bySymbol.TryGetValue(candle.Symbol, out var strategies) || strategies.Length == 0)
            return [];

        var signals = new List<Signal>();
        foreach (var strategy in strategies)
        {
            try
            {
                signals.AddRange(strategy.OnClosedCandle(candle));
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Strategy {Name} threw on {Symbol}.", strategy.Name, candle.Symbol);
            }
        }
        return signals;
    }

    private static IStrategy[] Build(IEnumerable<StrategyConfigEntity> cfgs) =>
        cfgs.Where(c => c.Enabled)
            .Select(c => StrategyFactory.Create(c.StrategyType, c.ParamsJson))
            .ToArray();
}
