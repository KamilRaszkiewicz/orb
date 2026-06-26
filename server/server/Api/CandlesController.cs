using Microsoft.AspNetCore.Mvc;
using Orb.Server.Storage;

namespace Orb.Server.Api;

/// <summary>Canonical candle in unix seconds, ready for lightweight-charts.</summary>
public sealed record CandleHistoryDto(long Time, double Open, double High, double Low, double Close, double Volume);

/// <summary>
/// Serves the locally-aggregated historical candles the ingestion layer has
/// persisted. The frontend loads this once per symbol, then keeps in sync via
/// the SignalR feed. Times are unix seconds (UTC).
/// </summary>
[ApiController]
[Route("api/candles")]
public sealed class CandlesController(ICandleRepository candles) : ControllerBase
{
    [HttpGet("{symbol}")]
    public async Task<IReadOnlyList<CandleHistoryDto>> Get(
        string symbol,
        [FromQuery] long? fromSec,
        [FromQuery] long? toSec,
        CancellationToken ct)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        var fromMs = (fromSec ?? 0) * 1000L;
        var toMs = toSec is { } t ? t * 1000L : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        var rows = await candles.GetRangeAsync(symbol, fromMs, toMs, ct);
        return rows
            .Select(c => new CandleHistoryDto(c.OpenTimeUnixMs / 1000, c.Open, c.High, c.Low, c.Close, c.Volume))
            .ToList();
    }
}
