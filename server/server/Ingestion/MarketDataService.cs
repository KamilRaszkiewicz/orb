using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using Orb.Server.Analysis;
using Orb.Server.Finnhub;
using Orb.Server.Realtime;
using Orb.Server.Storage;

namespace Orb.Server.Ingestion;

/// <summary>
/// Orchestrates the ingestion pipeline and is the only thing that bridges it to
/// the presentation layer:
///   Finnhub feed → CandleAggregator → (updates channel) → SignalR + strategies
///                → (trades channel)  → Timescale hypertable (raw, batched)
///
/// The feed's synchronous TradesReceived callback only enqueues onto channels, so
/// the receive loop never blocks on the database or the network. Raw trades are
/// the only thing persisted — candles are a Timescale continuous aggregate over
/// them. The in-memory aggregator is kept solely to drive low-latency realtime
/// updates (forming candles for the chart) and live strategy signals.
/// </summary>
public sealed class MarketDataService(
    FinnhubFeed feed,
    CandleAggregator aggregator,
    IHubContext<MarketHub, IMarketClient> hub,
    ITickerRepository tickers,
    ITradeRepository trades,
    ISignalRepository signalsRepo,
    StrategyEngine strategies,
    ILogger<MarketDataService> logger) : BackgroundService
{
    private readonly Channel<CandleUpdate> _updates =
        Channel.CreateUnbounded<CandleUpdate>(new UnboundedChannelOptions { SingleReader = true });

    private readonly Channel<Trade> _rawTrades =
        Channel.CreateUnbounded<Trade>(new UnboundedChannelOptions { SingleReader = true });

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        feed.TradesReceived += OnTrades;

        // Don't let a DB hiccup at startup take down the host; the feed should
        // still run (raw trades buffer and retry). Restart once the DB is up to
        // pick up the watchlist + strategy config.
        try
        {
            await ResubscribeWatchlistAsync(stoppingToken);
            await strategies.InitializeAsync(stoppingToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Startup DB init failed (is PostgreSQL up?). Continuing without watchlist/strategies.");
        }

        var updatesConsumer = ConsumeUpdatesAsync(stoppingToken);
        var tradesConsumer = PersistTradesAsync(stoppingToken);
        try
        {
            await feed.RunAsync(stoppingToken);
        }
        finally
        {
            feed.TradesReceived -= OnTrades;
            _updates.Writer.TryComplete();
            _rawTrades.Writer.TryComplete();
            await Task.WhenAll(updatesConsumer, tradesConsumer);
        }
    }

    private async Task ResubscribeWatchlistAsync(CancellationToken ct)
    {
        foreach (var t in await tickers.GetAllAsync(ct))
            await feed.SubscribeAsync(t.Symbol, ct);
    }

    private void OnTrades(IReadOnlyList<Trade> incoming)
    {
        foreach (var trade in incoming)
        {
            _rawTrades.Writer.TryWrite(trade); // persist raw
            foreach (var update in aggregator.AddTrade(trade))
                _updates.Writer.TryWrite(update); // drive realtime + strategies
        }
    }

    private async Task ConsumeUpdatesAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var update in _updates.Reader.ReadAllAsync(ct))
            {
                await BroadcastAsync(update, ct);
                if (update.Closed)
                    await RunStrategiesAsync(update.Candle, ct);
            }
        }
        catch (OperationCanceledException) { /* shutting down */ }
    }

    // Drain raw trades in bursts and bulk-COPY them into the hypertable, so DB
    // writes are batched instead of one round-trip per tick.
    private async Task PersistTradesAsync(CancellationToken ct)
    {
        var buffer = new List<Trade>(1024);
        try
        {
            while (await _rawTrades.Reader.WaitToReadAsync(ct))
            {
                buffer.Clear();
                while (buffer.Count < 1000 && _rawTrades.Reader.TryRead(out var trade))
                    buffer.Add(trade);

                try { await trades.AddBatchAsync(buffer, ct); }
                catch (Exception ex) { logger.LogWarning(ex, "Failed to persist {Count} trades.", buffer.Count); }
            }
        }
        catch (OperationCanceledException) { /* shutting down */ }
    }

    private async Task BroadcastAsync(CandleUpdate update, CancellationToken ct)
    {
        var c = update.Candle;
        var dto = new CandleDto(c.Symbol, c.OpenTimeMs / 1000, c.Open, c.High, c.Low, c.Close, c.Volume, update.Closed);
        try
        {
            await hub.Clients.Group(c.Symbol).Candle(dto);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Failed to broadcast candle for {Symbol}.", c.Symbol);
        }
    }

    // Run the symbol's strategies on the just-closed candle; persist and push any
    // signals. This is the live half of the "write once, run live + backtest" model.
    private async Task RunStrategiesAsync(Candle candle, CancellationToken ct)
    {
        foreach (var signal in strategies.OnClosedCandle(candle))
        {
            try
            {
                await signalsRepo.AddAsync(new SignalEntity
                {
                    Symbol = signal.Symbol,
                    TimeMs = signal.TimeMs,
                    Kind = signal.Kind.ToString(),
                    Price = signal.Price,
                    Strategy = signal.Strategy,
                    Reason = signal.Reason,
                }, ct);

                await hub.Clients.Group(signal.Symbol).Signal(new SignalDto(
                    signal.Symbol, signal.TimeMs / 1000, signal.Kind.ToString(),
                    signal.Price, signal.Strategy, signal.Reason));
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to handle signal for {Symbol}.", signal.Symbol);
            }
        }
    }
}
