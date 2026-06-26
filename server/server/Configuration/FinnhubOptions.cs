namespace Orb.Server.Configuration;

/// <summary>
/// Finnhub connection settings. Bound from configuration section "Finnhub".
/// The API key should be supplied via user-secrets or the FINNHUB_API_KEY
/// environment variable so it never lands in source control.
/// </summary>
public sealed class FinnhubOptions
{
    public const string SectionName = "Finnhub";

    /// <summary>Finnhub API token. Required.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>REST base URL (non-premium / free tier).</summary>
    public string RestBaseUrl { get; set; } = "https://finnhub.io/api/v1";

    /// <summary>WebSocket base URL (non-premium endpoint). Token is appended at connect time.</summary>
    public string WebSocketUrl { get; set; } = "wss://ws.finnhub.io";
}
