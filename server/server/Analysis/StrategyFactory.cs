using System.Text.Json;

namespace Orb.Server.Analysis;

/// <summary>
/// Builds <see cref="IStrategy"/> instances from a stored (type, paramsJson) pair.
/// The single place that maps strategy type strings to concrete classes, used by
/// both the live engine and backtests.
/// </summary>
public static class StrategyFactory
{
    public const string Orb = "ORB";
    public const string EmaCross = "EMACROSS";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public static IStrategy Create(string type, string? paramsJson)
    {
        switch (type.Trim().ToUpperInvariant())
        {
            case Orb:
                return new OrbStrategy(Parse<OrbParams>(paramsJson) ?? new OrbParams());
            case EmaCross:
                return new EmaCrossStrategy(Parse<EmaCrossParams>(paramsJson) ?? new EmaCrossParams());
            default:
                throw new ArgumentException($"Unknown strategy type '{type}'.", nameof(type));
        }
    }

    private static T? Parse<T>(string? json) where T : class =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<T>(json, JsonOpts);
}
