using Orb.Server.Ingestion;

namespace Orb.Server.Analysis;

/// <summary>
/// Classic fast/slow EMA crossover. Goes long when the fast EMA crosses above the
/// slow one and short on the opposite cross, flipping position on each cross. Both
/// EMAs are seeded with the first close, so no cross fires until they diverge.
/// </summary>
public sealed class EmaCrossStrategy : IStrategy
{
    private readonly Ema _fast;
    private readonly Ema _slow;
    private int? _prevSign;
    private int _position;

    public EmaCrossStrategy(EmaCrossParams p)
    {
        _fast = new Ema(p.FastPeriod);
        _slow = new Ema(p.SlowPeriod);
    }

    public string Name => $"EMA {_fast.Period}/{_slow.Period}";

    public IEnumerable<Signal> OnClosedCandle(Candle c)
    {
        var fast = _fast.Update(c.Close);
        var slow = _slow.Update(c.Close);
        var sign = fast > slow ? 1 : fast < slow ? -1 : 0;

        var signals = new List<Signal>();
        if (_prevSign is int prev && sign != 0 && sign != prev)
        {
            if (sign > 0)
            {
                if (_position < 0) signals.Add(Sig(c, SignalKind.ExitShort, "EMA cross up"));
                signals.Add(Sig(c, SignalKind.EnterLong, $"EMA{_fast.Period} > EMA{_slow.Period}"));
                _position = 1;
            }
            else
            {
                if (_position > 0) signals.Add(Sig(c, SignalKind.ExitLong, "EMA cross down"));
                signals.Add(Sig(c, SignalKind.EnterShort, $"EMA{_fast.Period} < EMA{_slow.Period}"));
                _position = -1;
            }
        }

        if (sign != 0) _prevSign = sign;
        return signals;
    }

    private Signal Sig(Candle c, SignalKind kind, string reason) =>
        new(c.Symbol, c.OpenTimeMs, kind, c.Close, Name, reason);
}
