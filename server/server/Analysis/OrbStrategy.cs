using Orb.Server.Ingestion;

namespace Orb.Server.Analysis;

/// <summary>
/// Opening Range Breakout. Each session (keyed off 09:30 ET) it measures the
/// high/low of the first <c>WindowMinutes</c>, then enters on the first candle
/// that closes beyond that range (optionally gated by an EMA trend filter), and
/// flattens at the 16:00 close. State resets per session; the EMA filter runs
/// continuously across sessions.
/// </summary>
public sealed class OrbStrategy : IStrategy
{
    private readonly OrbParams _p;
    private readonly Ema? _emaFilter;

    private string? _sessionDate;
    private double _orbHigh = double.MinValue;
    private double _orbLow = double.MaxValue;
    private bool _enteredLong;
    private bool _enteredShort;
    private int _position; // -1 short, 0 flat, 1 long

    public OrbStrategy(OrbParams p)
    {
        _p = p;
        _emaFilter = p.EmaFilterPeriod is int period and > 0 ? new Ema(period) : null;
    }

    public string Name => $"ORB({_p.WindowMinutes}m)";

    public IEnumerable<Signal> OnClosedCandle(Candle c)
    {
        var et = EtClock.ToEastern(c.OpenTimeMs);
        var date = et.ToString("yyyy-MM-dd");
        var minutes = et.Hour * 60 + et.Minute;

        _emaFilter?.Update(c.Close); // keep the trend filter continuous

        if (_sessionDate != date) ResetSession(date);

        var signals = new List<Signal>();
        var windowEnd = EtClock.SessionOpenMinutes + _p.WindowMinutes;

        // Build the opening range; no trading inside the window.
        if (minutes >= EtClock.SessionOpenMinutes && minutes < windowEnd)
        {
            _orbHigh = Math.Max(_orbHigh, c.High);
            _orbLow = Math.Min(_orbLow, c.Low);
            return signals;
        }

        // Armed: between window end and the close.
        if (minutes >= windowEnd && minutes < EtClock.SessionCloseMinutes && _orbHigh > double.MinValue && _position == 0)
        {
            var emaOkLong = _emaFilter?.Value is not double e1 || c.Close > e1;
            var emaOkShort = _emaFilter?.Value is not double e2 || c.Close < e2;

            var allowLong = _p.Direction is OrbDirection.Both or OrbDirection.Long && !(_p.OneShotPerSession && _enteredLong);
            var allowShort = _p.Direction is OrbDirection.Both or OrbDirection.Short && !(_p.OneShotPerSession && _enteredShort);

            if (allowLong && c.Close > _orbHigh && emaOkLong)
            {
                signals.Add(Sig(c, SignalKind.EnterLong, $"close {c.Close:0.##} > ORB high {_orbHigh:0.##}"));
                _position = 1;
                _enteredLong = true;
            }
            else if (allowShort && c.Close < _orbLow && emaOkShort)
            {
                signals.Add(Sig(c, SignalKind.EnterShort, $"close {c.Close:0.##} < ORB low {_orbLow:0.##}"));
                _position = -1;
                _enteredShort = true;
            }
        }

        // Flatten at/after the session close.
        if (minutes >= EtClock.SessionCloseMinutes && _position != 0)
        {
            signals.Add(Sig(c, _position == 1 ? SignalKind.ExitLong : SignalKind.ExitShort, "session close"));
            _position = 0;
        }

        return signals;
    }

    private void ResetSession(string date)
    {
        _sessionDate = date;
        _orbHigh = double.MinValue;
        _orbLow = double.MaxValue;
        _enteredLong = false;
        _enteredShort = false;
        _position = 0;
    }

    private Signal Sig(Candle c, SignalKind kind, string reason) =>
        new(c.Symbol, c.OpenTimeMs, kind, c.Close, Name, reason);
}
