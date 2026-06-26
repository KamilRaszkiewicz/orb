using Microsoft.AspNetCore.Mvc;
using Orb.Server.Storage;

namespace Orb.Server.Api;

/// <summary>
/// The persisted strategy-signal log for a symbol — the basis for reviewing past
/// trades. The frontend loads this once, then appends live signals from SignalR.
/// </summary>
[ApiController]
[Route("api/signals")]
public sealed class SignalsController(ISignalRepository repo) : ControllerBase
{
    [HttpGet("{symbol}")]
    public async Task<IReadOnlyList<SignalDto>> Get(
        string symbol,
        [FromQuery] long? fromSec,
        [FromQuery] long? toSec,
        CancellationToken ct)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        var fromMs = (fromSec ?? 0) * 1000L;
        var toMs = toSec is { } t ? t * 1000L : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        var rows = await repo.GetRangeAsync(symbol, fromMs, toMs, ct);
        return rows
            .Select(s => new SignalDto(s.TimeMs / 1000, s.Kind, s.Price, s.Strategy, s.Reason))
            .ToList();
    }
}
