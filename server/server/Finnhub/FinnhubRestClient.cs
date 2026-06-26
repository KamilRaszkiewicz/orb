using System.Net;
using Microsoft.Extensions.Options;
using Orb.Server.Configuration;

namespace Orb.Server.Finnhub;

/// <summary>
/// Thin wrapper over the Finnhub REST API used by the presentation layer to
/// resolve symbols (search) and instrument metadata (profile). The API key is
/// attached here so it never reaches the browser.
/// </summary>
public sealed class FinnhubRestClient(HttpClient http, IOptions<FinnhubOptions> options, ILogger<FinnhubRestClient> logger)
{
    private readonly FinnhubOptions _opts = options.Value;

    public async Task<IReadOnlyList<SymbolSearchItem>> SearchAsync(string query, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];
        var url = $"{_opts.RestBaseUrl}/search?q={Uri.EscapeDataString(query)}&token={_opts.ApiKey}";
        var resp = await http.GetFromJsonAsync<SymbolSearchResponse>(url, ct);
        return resp?.Result ?? [];
    }

    /// <summary>
    /// Fetches the company/instrument profile (name, exchange, currency).
    /// Returns null when Finnhub has no profile (common for non-US or free-tier
    /// limited symbols); callers should fall back to search metadata.
    /// </summary>
    public async Task<CompanyProfile?> GetProfileAsync(string symbol, CancellationToken ct = default)
    {
        var url = $"{_opts.RestBaseUrl}/stock/profile2?symbol={Uri.EscapeDataString(symbol)}&token={_opts.ApiKey}";
        try
        {
            using var resp = await http.GetAsync(url, ct);
            if (resp.StatusCode == HttpStatusCode.Forbidden)
            {
                logger.LogWarning("Profile for {Symbol} is not available on the current Finnhub plan.", symbol);
                return null;
            }
            resp.EnsureSuccessStatusCode();
            var profile = await resp.Content.ReadFromJsonAsync<CompanyProfile>(ct);
            // Finnhub returns an empty object {} when nothing is found.
            return string.IsNullOrEmpty(profile?.Name) ? null : profile;
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Failed to fetch profile for {Symbol}.", symbol);
            return null;
        }
    }
}
