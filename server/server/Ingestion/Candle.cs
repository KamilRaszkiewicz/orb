namespace Orb.Server.Ingestion;

/// <summary>
/// A raw trade tick as emitted by the Finnhub feed, normalised for the aggregator.
/// </summary>
/// <param name="Symbol">Instrument symbol.</param>
/// <param name="Price">Last trade price.</param>
/// <param name="Volume">Trade volume.</param>
/// <param name="TimestampMs">Trade time, unix milliseconds UTC.</param>
public readonly record struct Trade(string Symbol, double Price, double Volume, long TimestampMs);

/// <summary>An OHLCV candle in the domain (decoupled from the EF entity).</summary>
public sealed class Candle
{
    public required string Symbol { get; init; }
    public required long OpenTimeMs { get; init; }
    public double Open { get; set; }
    public double High { get; set; }
    public double Low { get; set; }
    public double Close { get; set; }
    public double Volume { get; set; }
}

/// <summary>
/// Result of feeding a trade to the aggregator: the affected candle and whether
/// it just closed (i.e. a new bucket started, so this one is final and should be
/// persisted) or is still forming (realtime update only).
/// </summary>
/// <param name="Candle">The candle that changed.</param>
/// <param name="Closed">True if the candle is finalised.</param>
public readonly record struct CandleUpdate(Candle Candle, bool Closed);
