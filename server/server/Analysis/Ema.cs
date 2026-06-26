namespace Orb.Server.Analysis;

/// <summary>
/// Incremental exponential moving average — O(1) per candle, so it suits both the
/// live stream and backtests. Seeded with the first close; <see cref="Value"/> is
/// null until the first update.
/// </summary>
public sealed class Ema(int period)
{
    private readonly double _k = 2.0 / (period + 1);

    public int Period { get; } = period;
    public double? Value { get; private set; }

    public double Update(double close)
    {
        Value = Value is null ? close : close * _k + Value.Value * (1 - _k);
        return Value.Value;
    }
}
