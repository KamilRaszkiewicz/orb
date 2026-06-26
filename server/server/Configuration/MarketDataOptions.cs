namespace Orb.Server.Configuration;

/// <summary>
/// Ingestion-layer settings. The backend always aggregates a single canonical
/// base interval (default 1 minute); the frontend resamples to whatever display
/// interval the user picks and overlays the ORB window. Keeping one canonical
/// granularity in storage means we can always aggregate up for historical
/// analysis, never lose resolution.
/// </summary>
public sealed class MarketDataOptions
{
    public const string SectionName = "MarketData";

    /// <summary>Base candle length in seconds. 60 = 1-minute canonical candles.</summary>
    public int CandleIntervalSeconds { get; set; } = 60;
}
