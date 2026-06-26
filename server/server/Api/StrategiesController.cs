using Microsoft.AspNetCore.Mvc;
using Orb.Server.Analysis;
using Orb.Server.Storage;

namespace Orb.Server.Api;

public sealed record StrategyConfigDto(string StrategyType, bool Enabled, string ParamsJson);

/// <summary>
/// Per-ticker strategy configuration. The frontend reads/writes the full set for
/// a symbol; saving triggers a live reload so the running engine picks up changes
/// without a restart. Parameters travel as JSON, keeping new strategy types
/// schema-free.
/// </summary>
[ApiController]
[Route("api/strategies")]
public sealed class StrategiesController(
    IStrategyConfigRepository repo,
    StrategyEngine engine) : ControllerBase
{
    /// <summary>Strategy types the UI can offer, with their default parameters.</summary>
    [HttpGet("types")]
    public IReadOnlyList<StrategyConfigDto> Types() =>
    [
        new(StrategyFactory.Orb, true, System.Text.Json.JsonSerializer.Serialize(new OrbParams())),
        new(StrategyFactory.EmaCross, true, System.Text.Json.JsonSerializer.Serialize(new EmaCrossParams())),
    ];

    [HttpGet("{symbol}")]
    public async Task<IReadOnlyList<StrategyConfigDto>> Get(string symbol, CancellationToken ct)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        var rows = await repo.GetForSymbolAsync(symbol, ct);
        return rows.Select(r => new StrategyConfigDto(r.StrategyType, r.Enabled, r.ParamsJson)).ToList();
    }

    [HttpPut("{symbol}")]
    public async Task<IActionResult> Replace(string symbol, [FromBody] List<StrategyConfigDto> configs, CancellationToken ct)
    {
        symbol = symbol.Trim().ToUpperInvariant();

        // Validate each config builds before persisting.
        foreach (var c in configs)
        {
            try { StrategyFactory.Create(c.StrategyType, c.ParamsJson); }
            catch (Exception ex) { return BadRequest($"{c.StrategyType}: {ex.Message}"); }
        }

        await repo.ReplaceForSymbolAsync(symbol, configs.Select(c => new StrategyConfigEntity
        {
            Symbol = symbol,
            StrategyType = c.StrategyType,
            Enabled = c.Enabled,
            ParamsJson = c.ParamsJson,
        }), ct);

        await engine.ReloadAsync(symbol, ct);
        return NoContent();
    }
}
