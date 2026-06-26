using System.Text.Json.Serialization;

namespace Orb.Server.Finnhub;

// --- REST: symbol search (/search) ---

public sealed class SymbolSearchResponse
{
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("result")] public List<SymbolSearchItem> Result { get; set; } = [];
}

public sealed class SymbolSearchItem
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("displaySymbol")] public string DisplaySymbol { get; set; } = string.Empty;
    [JsonPropertyName("description")] public string Description { get; set; } = string.Empty;
    [JsonPropertyName("type")] public string Type { get; set; } = string.Empty;
}

// --- REST: company profile (/stock/profile2) ---

public sealed class CompanyProfile
{
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("exchange")] public string Exchange { get; set; } = string.Empty;
    [JsonPropertyName("currency")] public string Currency { get; set; } = string.Empty;
    [JsonPropertyName("ticker")] public string Ticker { get; set; } = string.Empty;
}

// --- WebSocket: trade messages ---

public sealed class FinnhubSocketMessage
{
    [JsonPropertyName("type")] public string Type { get; set; } = string.Empty;
    [JsonPropertyName("data")] public List<FinnhubTrade>? Data { get; set; }
}

public sealed class FinnhubTrade
{
    [JsonPropertyName("s")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("p")] public double Price { get; set; }
    [JsonPropertyName("t")] public long TimestampMs { get; set; }
    [JsonPropertyName("v")] public double Volume { get; set; }
    [JsonPropertyName("c")] public List<string>? Conditions { get; set; }
}
