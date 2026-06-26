using Dapper;
using NpgsqlTypes;
using Orb.Server.Ingestion;

namespace Orb.Server.Storage;

public interface ITickerRepository
{
    Task<IReadOnlyList<TickerEntity>> GetAllAsync(CancellationToken ct = default);
    Task<TickerEntity?> GetAsync(string symbol, CancellationToken ct = default);
    Task AddAsync(TickerEntity ticker, CancellationToken ct = default);
    Task<bool> RemoveAsync(string symbol, CancellationToken ct = default);
}

public interface ITradeRepository
{
    /// <summary>Bulk-insert raw trade ticks into the Timescale hypertable via COPY.</summary>
    Task AddBatchAsync(IReadOnlyList<Trade> trades, CancellationToken ct = default);
}

public interface ICandleRepository
{
    /// <summary>Read canonical 1-minute candles from the <c>candles_1m</c> continuous aggregate.</summary>
    Task<IReadOnlyList<CandleEntity>> GetRangeAsync(string symbol, long fromMs, long toMs, CancellationToken ct = default);
}

public interface IStrategyConfigRepository
{
    Task<IReadOnlyList<StrategyConfigEntity>> GetAllAsync(CancellationToken ct = default);
    Task<IReadOnlyList<StrategyConfigEntity>> GetForSymbolAsync(string symbol, CancellationToken ct = default);
    Task ReplaceForSymbolAsync(string symbol, IEnumerable<StrategyConfigEntity> configs, CancellationToken ct = default);
}

public interface ISignalRepository
{
    Task AddAsync(SignalEntity signal, CancellationToken ct = default);
    Task<IReadOnlyList<SignalEntity>> GetRangeAsync(string symbol, long fromMs, long toMs, CancellationToken ct = default);
}

// Repositories are stateless (a connection is opened per call) → singletons.
// Column names are snake_case; Dapper maps them to PascalCase properties via
// DefaultTypeMap.MatchNamesWithUnderscores (set in Program.cs).

public sealed class TickerRepository(IDbConnectionFactory factory) : ITickerRepository
{
    public async Task<IReadOnlyList<TickerEntity>> GetAllAsync(CancellationToken ct = default)
    {
        using var db = factory.Create();
        var rows = await db.QueryAsync<TickerEntity>(new CommandDefinition(
            "SELECT symbol, description, exchange, currency, added_at_unix_ms FROM tickers ORDER BY symbol;",
            cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<TickerEntity?> GetAsync(string symbol, CancellationToken ct = default)
    {
        using var db = factory.Create();
        return await db.QuerySingleOrDefaultAsync<TickerEntity>(new CommandDefinition(
            "SELECT symbol, description, exchange, currency, added_at_unix_ms FROM tickers WHERE symbol = @symbol;",
            new { symbol }, cancellationToken: ct));
    }

    public async Task AddAsync(TickerEntity ticker, CancellationToken ct = default)
    {
        using var db = factory.Create();
        await db.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO tickers (symbol, description, exchange, currency, added_at_unix_ms)
            VALUES (@Symbol, @Description, @Exchange, @Currency, @AddedAtUnixMs);
            """,
            ticker, cancellationToken: ct));
    }

    public async Task<bool> RemoveAsync(string symbol, CancellationToken ct = default)
    {
        using var db = factory.Create();
        var affected = await db.ExecuteAsync(new CommandDefinition(
            "DELETE FROM tickers WHERE symbol = @symbol;",
            new { symbol }, cancellationToken: ct));
        return affected > 0;
    }
}

public sealed class TradeRepository(IDbConnectionFactory factory) : ITradeRepository
{
    public async Task AddBatchAsync(IReadOnlyList<Trade> trades, CancellationToken ct = default)
    {
        if (trades.Count == 0) return;

        await using var db = await factory.CreateAsync(ct);
        await using var writer = await db.BeginBinaryImportAsync(
            "COPY trades (time, symbol, price, volume) FROM STDIN (FORMAT BINARY)", ct);

        foreach (var t in trades)
        {
            await writer.StartRowAsync(ct);
            await writer.WriteAsync(DateTimeOffset.FromUnixTimeMilliseconds(t.TimestampMs).UtcDateTime, NpgsqlDbType.TimestampTz, ct);
            await writer.WriteAsync(t.Symbol, NpgsqlDbType.Text, ct);
            await writer.WriteAsync(t.Price, NpgsqlDbType.Double, ct);
            await writer.WriteAsync(t.Volume, NpgsqlDbType.Double, ct);
        }

        await writer.CompleteAsync(ct);
    }
}

public sealed class CandleRepository(IDbConnectionFactory factory) : ICandleRepository
{
    public async Task<IReadOnlyList<CandleEntity>> GetRangeAsync(string symbol, long fromMs, long toMs, CancellationToken ct = default)
    {
        using var db = factory.Create();
        var rows = await db.QueryAsync<CandleEntity>(new CommandDefinition(
            """
            SELECT symbol,
                   (extract(epoch FROM bucket) * 1000)::bigint AS open_time_unix_ms,
                   open, high, low, close, volume
            FROM candles_1m
            WHERE symbol = @symbol
              AND bucket >= to_timestamp(@fromMs / 1000.0)
              AND bucket <= to_timestamp(@toMs / 1000.0)
            ORDER BY bucket;
            """,
            new { symbol, fromMs, toMs }, cancellationToken: ct));
        return rows.ToList();
    }
}

public sealed class StrategyConfigRepository(IDbConnectionFactory factory) : IStrategyConfigRepository
{
    public async Task<IReadOnlyList<StrategyConfigEntity>> GetAllAsync(CancellationToken ct = default)
    {
        using var db = factory.Create();
        var rows = await db.QueryAsync<StrategyConfigEntity>(new CommandDefinition(
            "SELECT id, symbol, strategy_type, enabled, params_json FROM strategy_configs;",
            cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<IReadOnlyList<StrategyConfigEntity>> GetForSymbolAsync(string symbol, CancellationToken ct = default)
    {
        using var db = factory.Create();
        var rows = await db.QueryAsync<StrategyConfigEntity>(new CommandDefinition(
            "SELECT id, symbol, strategy_type, enabled, params_json FROM strategy_configs WHERE symbol = @symbol;",
            new { symbol }, cancellationToken: ct));
        return rows.ToList();
    }

    public async Task ReplaceForSymbolAsync(string symbol, IEnumerable<StrategyConfigEntity> configs, CancellationToken ct = default)
    {
        await using var db = await factory.CreateAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);

        await db.ExecuteAsync(new CommandDefinition(
            "DELETE FROM strategy_configs WHERE symbol = @symbol;",
            new { symbol }, tx, cancellationToken: ct));

        await db.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO strategy_configs (symbol, strategy_type, enabled, params_json)
            VALUES (@Symbol, @StrategyType, @Enabled, @ParamsJson);
            """,
            configs.Select(c => new
            {
                Symbol = symbol,
                c.StrategyType,
                c.Enabled,
                c.ParamsJson,
            }),
            tx, cancellationToken: ct));

        await tx.CommitAsync(ct);
    }
}

public sealed class SignalRepository(IDbConnectionFactory factory) : ISignalRepository
{
    public async Task AddAsync(SignalEntity signal, CancellationToken ct = default)
    {
        using var db = factory.Create();
        await db.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO signals (symbol, time_ms, kind, price, strategy, reason)
            VALUES (@Symbol, @TimeMs, @Kind, @Price, @Strategy, @Reason);
            """,
            signal, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<SignalEntity>> GetRangeAsync(string symbol, long fromMs, long toMs, CancellationToken ct = default)
    {
        using var db = factory.Create();
        var rows = await db.QueryAsync<SignalEntity>(new CommandDefinition(
            """
            SELECT id, symbol, time_ms, kind, price, strategy, reason
            FROM signals
            WHERE symbol = @symbol AND time_ms >= @fromMs AND time_ms <= @toMs
            ORDER BY time_ms;
            """,
            new { symbol, fromMs, toMs }, cancellationToken: ct));
        return rows.ToList();
    }
}
