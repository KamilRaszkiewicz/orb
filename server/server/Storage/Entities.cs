namespace Orb.Server.Storage;

/// <summary>A symbol the user is watching for ORB trading.</summary>
public sealed class TickerEntity
{
    /// <summary>Finnhub symbol, e.g. "AAPL" or "BINANCE:BTCUSDT". Primary key.</summary>
    public string Symbol { get; set; } = string.Empty;

    /// <summary>Company / instrument name from the Finnhub profile.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Exchange / venue the instrument trades on.</summary>
    public string Exchange { get; set; } = string.Empty;

    /// <summary>Quote currency, when known.</summary>
    public string Currency { get; set; } = string.Empty;

    /// <summary>When the ticker was added to the watchlist (unix ms, UTC).</summary>
    public long AddedAtUnixMs { get; set; }
}

/// <summary>
/// A canonical (1-minute) OHLCV candle read from the <c>candles_1m</c> Timescale
/// continuous aggregate (not a stored table — derived from raw trades).
/// </summary>
public sealed class CandleEntity
{
    public string Symbol { get; set; } = string.Empty;

    /// <summary>Bucket start time, unix ms UTC.</summary>
    public long OpenTimeUnixMs { get; set; }

    public double Open { get; set; }
    public double High { get; set; }
    public double Low { get; set; }
    public double Close { get; set; }
    public double Volume { get; set; }
}

/// <summary>A strategy configured for one ticker. Parameters are stored as JSON
/// so new strategy types can add fields without a schema change.</summary>
public sealed class StrategyConfigEntity
{
    public long Id { get; set; }
    public string Symbol { get; set; } = string.Empty;

    /// <summary>Strategy type discriminator, e.g. "ORB" or "EMACROSS".</summary>
    public string StrategyType { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    /// <summary>Serialized strategy parameters (shape depends on StrategyType).</summary>
    public string ParamsJson { get; set; } = "{}";
}

/// <summary>A persisted strategy signal — the building block of the trade log.</summary>
public sealed class SignalEntity
{
    public long Id { get; set; }
    public string Symbol { get; set; } = string.Empty;

    /// <summary>Candle time the signal fired on, unix ms UTC.</summary>
    public long TimeMs { get; set; }

    /// <summary>Signal kind as text (EnterLong/EnterShort/ExitLong/ExitShort).</summary>
    public string Kind { get; set; } = string.Empty;

    public double Price { get; set; }
    public string Strategy { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}
