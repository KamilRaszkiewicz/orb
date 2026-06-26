using Dapper;
using Npgsql;

namespace Orb.Server.Storage;

/// <summary>Creates open PostgreSQL connections for Dapper and Timescale COPY.</summary>
public interface IDbConnectionFactory
{
    NpgsqlConnection Create();
    Task<NpgsqlConnection> CreateAsync(CancellationToken ct = default);
}

public sealed class NpgsqlConnectionFactory : IDbConnectionFactory
{
    private readonly string _connectionString;

    public NpgsqlConnectionFactory(IConfiguration config)
    {
        _connectionString = config.GetConnectionString("Postgres")
            ?? "Host=localhost;Port=5432;Database=orb;Username=orb;Password=orb";
    }

    public NpgsqlConnection Create()
    {
        var connection = new NpgsqlConnection(_connectionString);
        connection.Open();
        return connection;
    }

    public async Task<NpgsqlConnection> CreateAsync(CancellationToken ct = default)
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        return connection;
    }
}

/// <summary>
/// The schema lives in schema/schema.sql (run via psql or applied automatically
/// by docker-compose) — not created from code, because Timescale hypertables and
/// continuous aggregates can't be created inside a transaction. This just checks
/// connectivity and that the schema has been applied, logging actionable hints.
/// </summary>
public static class DatabaseInitializer
{
    public static async Task VerifyAsync(IDbConnectionFactory factory, ILogger logger)
    {
        try
        {
            await using var db = await factory.CreateAsync();
            var tradesTable = await db.ExecuteScalarAsync<string?>("SELECT to_regclass('public.trades')::text;");
            if (tradesTable is null)
                logger.LogWarning("Database reachable but schema is missing. Apply schema/schema.sql (see README).");
            else
                logger.LogInformation("PostgreSQL/TimescaleDB schema present.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Cannot reach PostgreSQL. Is it running and is ConnectionStrings:Postgres correct? " +
                                "Tip: `docker compose up -d`.");
        }
    }
}
