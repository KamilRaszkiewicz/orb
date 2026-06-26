using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using Orb.Server.Configuration;

namespace Orb.Server.Ingestion;

/// <summary>
/// Turns a stream of raw trades into canonical fixed-interval OHLCV candles.
/// Pure ingestion logic with no knowledge of storage or transport: feed it
/// trades, get back <see cref="CandleUpdate"/>s describing the forming candle
/// and any candle that just closed. Trades are delivered serially from the feed
/// receive loop, so per-symbol state needs no locking.
/// </summary>
public sealed class CandleAggregator(IOptions<MarketDataOptions> options)
{
    private readonly long _intervalMs = options.Value.CandleIntervalSeconds * 1000L;
    private readonly ConcurrentDictionary<string, Candle> _current = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<CandleUpdate> AddTrade(in Trade trade)
    {
        var bucketStart = trade.TimestampMs - (trade.TimestampMs % _intervalMs);

        if (!_current.TryGetValue(trade.Symbol, out var candle))
        {
            var fresh = Start(trade, bucketStart);
            _current[trade.Symbol] = fresh;
            return [new CandleUpdate(Snapshot(fresh), Closed: false)];
        }

        if (bucketStart == candle.OpenTimeMs)
        {
            Apply(candle, trade);
            return [new CandleUpdate(Snapshot(candle), Closed: false)];
        }

        if (bucketStart > candle.OpenTimeMs)
        {
            // A newer bucket started: the previous candle is now final.
            var closed = new CandleUpdate(Snapshot(candle), Closed: true);
            var fresh = Start(trade, bucketStart);
            _current[trade.Symbol] = fresh;
            return [closed, new CandleUpdate(Snapshot(fresh), Closed: false)];
        }

        // Out-of-order/late tick for an already-closed bucket: ignore.
        return [];
    }

    private static Candle Start(in Trade t, long bucketStart) => new()
    {
        Symbol = t.Symbol,
        OpenTimeMs = bucketStart,
        Open = t.Price,
        High = t.Price,
        Low = t.Price,
        Close = t.Price,
        Volume = t.Volume,
    };

    private static void Apply(Candle c, in Trade t)
    {
        if (t.Price > c.High) c.High = t.Price;
        if (t.Price < c.Low) c.Low = t.Price;
        c.Close = t.Price;
        c.Volume += t.Volume;
    }

    // Hand out an immutable snapshot so downstream consumers never see the
    // mutable forming candle change underneath them.
    private static Candle Snapshot(Candle c) => new()
    {
        Symbol = c.Symbol,
        OpenTimeMs = c.OpenTimeMs,
        Open = c.Open,
        High = c.High,
        Low = c.Low,
        Close = c.Close,
        Volume = c.Volume,
    };
}
