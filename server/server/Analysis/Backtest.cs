using Orb.Server.Ingestion;
using Orb.Server.Storage;

namespace Orb.Server.Analysis;

public sealed record BacktestTrade(
    long EntryTime, double EntryPrice,
    long ExitTime, double ExitPrice,
    string Direction, double PnlPct);

public sealed record BacktestReport(
    int Trades,
    int Wins,
    double WinRatePct,
    double TotalReturnPct,
    IReadOnlyList<BacktestTrade> TradeList,
    IReadOnlyList<Signal> Signals);

/// <summary>
/// Replays stored candles through a freshly-built strategy instance — the exact
/// same code path as live trading — then evaluates the emitted signals with a
/// simple always-in-one-position model to produce a P&amp;L report. This is what
/// makes the live/backtest results consistent.
/// </summary>
public sealed class BacktestRunner(ICandleRepository candles)
{
    public async Task<BacktestReport> RunAsync(string symbol, IStrategy strategy, long fromMs, long toMs, CancellationToken ct = default)
    {
        var rows = await candles.GetRangeAsync(symbol, fromMs, toMs, ct);

        var signals = new List<Signal>();
        Candle? last = null;
        foreach (var row in rows)
        {
            var candle = ToDomain(row);
            last = candle;
            signals.AddRange(strategy.OnClosedCandle(candle));
        }

        var trades = Evaluate(signals, last);
        var wins = trades.Count(t => t.PnlPct > 0);
        var total = trades.Sum(t => t.PnlPct);
        var winRate = trades.Count > 0 ? 100.0 * wins / trades.Count : 0;

        return new BacktestReport(trades.Count, wins, winRate, total, trades, signals);
    }

    private static List<BacktestTrade> Evaluate(List<Signal> signals, Candle? last)
    {
        var trades = new List<BacktestTrade>();
        var position = 0; // -1 short, 0 flat, 1 long
        long entryTime = 0;
        var entryPrice = 0.0;

        void Close(long time, double price)
        {
            if (position == 0) return;
            var dir = position > 0 ? "Long" : "Short";
            var pnl = position > 0
                ? (price - entryPrice) / entryPrice * 100.0
                : (entryPrice - price) / entryPrice * 100.0;
            trades.Add(new BacktestTrade(entryTime, entryPrice, time, price, dir, pnl));
            position = 0;
        }

        void Open(int dir, Signal s)
        {
            position = dir;
            entryTime = s.TimeMs;
            entryPrice = s.Price;
        }

        foreach (var s in signals)
        {
            switch (s.Kind)
            {
                case SignalKind.EnterLong:
                    if (position < 0) Close(s.TimeMs, s.Price);
                    if (position == 0) Open(1, s);
                    break;
                case SignalKind.EnterShort:
                    if (position > 0) Close(s.TimeMs, s.Price);
                    if (position == 0) Open(-1, s);
                    break;
                case SignalKind.ExitLong:
                    if (position > 0) Close(s.TimeMs, s.Price);
                    break;
                case SignalKind.ExitShort:
                    if (position < 0) Close(s.TimeMs, s.Price);
                    break;
            }
        }

        // Close any open position at the last candle so the report is complete.
        if (position != 0 && last is not null) Close(last.OpenTimeMs, last.Close);
        return trades;
    }

    private static Candle ToDomain(CandleEntity e) => new()
    {
        Symbol = e.Symbol,
        OpenTimeMs = e.OpenTimeUnixMs,
        Open = e.Open,
        High = e.High,
        Low = e.Low,
        Close = e.Close,
        Volume = e.Volume,
    };
}
