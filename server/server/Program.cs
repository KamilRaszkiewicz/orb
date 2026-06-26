using Orb.Server.Analysis;
using Orb.Server.Configuration;
using Orb.Server.Finnhub;
using Orb.Server.Ingestion;
using Orb.Server.Realtime;
using Orb.Server.Storage;

var builder = WebApplication.CreateBuilder(args);

// Map snake_case columns (e.g. open_time_unix_ms) to PascalCase properties.
Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;

// --- Options ---
builder.Services.Configure<FinnhubOptions>(builder.Configuration.GetSection(FinnhubOptions.SectionName));
builder.Services.Configure<MarketDataOptions>(builder.Configuration.GetSection(MarketDataOptions.SectionName));
// Allow the key to come from the FINNHUB_API_KEY env var without the Finnhub__ prefix.
builder.Services.PostConfigure<FinnhubOptions>(o =>
{
    var fromEnv = Environment.GetEnvironmentVariable("FINNHUB_API_KEY");
    if (!string.IsNullOrWhiteSpace(fromEnv)) o.ApiKey = fromEnv;
});

// --- Storage (Dapper + PostgreSQL/TimescaleDB). Repositories are stateless singletons. ---
builder.Services.AddSingleton<IDbConnectionFactory, NpgsqlConnectionFactory>();
builder.Services.AddSingleton<ITickerRepository, TickerRepository>();
builder.Services.AddSingleton<ITradeRepository, TradeRepository>();
builder.Services.AddSingleton<ICandleRepository, CandleRepository>();
builder.Services.AddSingleton<IStrategyConfigRepository, StrategyConfigRepository>();
builder.Services.AddSingleton<ISignalRepository, SignalRepository>();

// --- Analysis layer (strategies / signals / backtest) ---
builder.Services.AddSingleton<StrategyEngine>();
builder.Services.AddSingleton<BacktestRunner>();

// --- Ingestion layer (singletons; the hosted service drives the pipeline) ---
builder.Services.AddSingleton<FinnhubFeed>();
builder.Services.AddSingleton<CandleAggregator>();
builder.Services.AddHostedService<MarketDataService>();
builder.Services.AddHttpClient<FinnhubRestClient>();

// --- Presentation ---
builder.Services.AddControllers();
builder.Services.AddSignalR();
builder.Services.AddOpenApi();

const string CorsPolicy = "frontend";
builder.Services.AddCors(o => o.AddPolicy(CorsPolicy, p => p
    .WithOrigins("http://localhost:5173", "http://127.0.0.1:5173")
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials())); // credentials required for SignalR

var app = builder.Build();

// Schema is managed by schema/schema.sql; just verify connectivity + presence.
await DatabaseInitializer.VerifyAsync(app.Services.GetRequiredService<IDbConnectionFactory>(), app.Logger);

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.UseCors(CorsPolicy);
app.MapControllers();
app.MapHub<MarketHub>("/hubs/market");

app.Run();
