using Microsoft.AspNetCore.Mvc;
using Orb.Server.Analysis;
using Orb.Server.Finnhub;
using Orb.Server.Storage;

namespace Orb.Server.Api;

public sealed record TickerDto(string Symbol, string Description, string Exchange, string Currency);
public sealed record SearchResultDto(string Symbol, string Description, string Type);
public sealed record AddTickerRequest(string Symbol);

/// <summary>
/// Watchlist management + symbol search. Adding a ticker resolves its metadata
/// from Finnhub, persists it, and subscribes the live feed; removing it does the
/// reverse. Presentation layer only — it never touches the trade stream directly.
/// </summary>
[ApiController]
[Route("api/tickers")]
public sealed class TickersController(
    ITickerRepository tickers,
    FinnhubRestClient finnhub,
    FinnhubFeed feed,
    StrategyEngine strategies) : ControllerBase
{
    [HttpGet]
    public async Task<IReadOnlyList<TickerDto>> GetAll(CancellationToken ct)
    {
        var all = await tickers.GetAllAsync(ct);
        return all.Select(t => new TickerDto(t.Symbol, t.Description, t.Exchange, t.Currency)).ToList();
    }

    [HttpGet("search")]
    public async Task<IReadOnlyList<SearchResultDto>> Search([FromQuery] string q, CancellationToken ct)
    {
        var items = await finnhub.SearchAsync(q, ct);
        return items.Select(i => new SearchResultDto(i.Symbol, i.Description, i.Type)).ToList();
    }

    [HttpPost]
    public async Task<ActionResult<TickerDto>> Add([FromBody] AddTickerRequest request, CancellationToken ct)
    {
        var symbol = request.Symbol?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(symbol))
            return BadRequest("Symbol is required.");

        if (await tickers.GetAsync(symbol, ct) is not null)
            return Conflict($"{symbol} is already on the watchlist.");

        // Enrich with company name + exchange; fall back gracefully when the
        // free tier has no profile for the symbol.
        var profile = await finnhub.GetProfileAsync(symbol, ct);
        var description = profile?.Name ?? "";
        var exchange = profile?.Exchange ?? "";
        var currency = profile?.Currency ?? "";

        if (string.IsNullOrEmpty(description))
        {
            var match = (await finnhub.SearchAsync(symbol, ct))
                .FirstOrDefault(i => string.Equals(i.Symbol, symbol, StringComparison.OrdinalIgnoreCase));
            description = match?.Description ?? symbol;
        }

        var entity = new TickerEntity
        {
            Symbol = symbol,
            Description = description,
            Exchange = exchange,
            Currency = currency,
            AddedAtUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        };
        await tickers.AddAsync(entity, ct);
        await feed.SubscribeAsync(symbol, ct);

        return CreatedAtAction(nameof(GetAll), new TickerDto(symbol, description, exchange, currency));
    }

    [HttpDelete("{symbol}")]
    public async Task<IActionResult> Remove(string symbol, CancellationToken ct)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        var removed = await tickers.RemoveAsync(symbol, ct);
        if (!removed) return NotFound();
        await feed.UnsubscribeAsync(symbol, ct);
        strategies.Remove(symbol);
        return NoContent();
    }
}
