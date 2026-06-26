using Microsoft.AspNetCore.Mvc;
using Orb.Server.Analysis;

namespace Orb.Server.Api;

public sealed record BacktestRequest(
    string Symbol,
    string StrategyType,
    string ParamsJson,
    long? FromSec,
    long? ToSec);

public sealed record SignalDto(long Time, string Kind, double Price, string Strategy, string Reason);

public sealed record BacktestResponse(
    int Trades,
    int Wins,
    double WinRatePct,
    double TotalReturnPct,
    IReadOnlyList<BacktestTrade> TradeList,
    IReadOnlyList<SignalDto> Signals);

/// <summary>
/// Runs a strategy over stored candles and returns a P&amp;L report. Uses the same
/// strategy classes as the live engine, so a backtest is a faithful replay.
/// </summary>
[ApiController]
[Route("api/backtest")]
public sealed class BacktestController(BacktestRunner runner) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<BacktestResponse>> Run([FromBody] BacktestRequest req, CancellationToken ct)
    {
        var symbol = req.Symbol.Trim().ToUpperInvariant();

        IStrategy strategy;
        try { strategy = StrategyFactory.Create(req.StrategyType, req.ParamsJson); }
        catch (Exception ex) { return BadRequest(ex.Message); }

        var fromMs = (req.FromSec ?? 0) * 1000L;
        var toMs = req.ToSec is { } t ? t * 1000L : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        var report = await runner.RunAsync(symbol, strategy, fromMs, toMs, ct);

        var signals = report.Signals
            .Select(s => new SignalDto(s.TimeMs / 1000, s.Kind.ToString(), s.Price, s.Strategy, s.Reason))
            .ToList();

        return new BacktestResponse(
            report.Trades, report.Wins, report.WinRatePct, report.TotalReturnPct, report.TradeList, signals);
    }
}
