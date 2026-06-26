namespace Orb.Server.Analysis;

public enum OrbDirection { Both, Long, Short }

/// <summary>Parameters for the Opening Range Breakout strategy (stored as JSON).</summary>
public sealed class OrbParams
{
    /// <summary>Length of the opening range from 09:30 ET, in minutes.</summary>
    public int WindowMinutes { get; set; } = 15;

    /// <summary>Which breakout directions to trade.</summary>
    public OrbDirection Direction { get; set; } = OrbDirection.Both;

    /// <summary>Optional trend filter: only go long above / short below this EMA. Null = off.</summary>
    public int? EmaFilterPeriod { get; set; }

    /// <summary>If true, at most one entry per direction per session.</summary>
    public bool OneShotPerSession { get; set; } = true;
}

/// <summary>Parameters for the EMA-cross strategy (stored as JSON).</summary>
public sealed class EmaCrossParams
{
    public int FastPeriod { get; set; } = 9;
    public int SlowPeriod { get; set; } = 21;
}
