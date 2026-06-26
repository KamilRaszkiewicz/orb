namespace Orb.Server.Analysis;

/// <summary>
/// Converts UTC trade times to US/Eastern wall-clock — the reference for the
/// 09:30 regular-session open that ORB keys off. Handles DST automatically via
/// the OS time-zone database (tries IANA first, then the Windows id).
/// </summary>
public static class EtClock
{
    public const int SessionOpenMinutes = 9 * 60 + 30;  // 09:30
    public const int SessionCloseMinutes = 16 * 60;     // 16:00

    private static readonly TimeZoneInfo Eastern = Resolve();

    private static TimeZoneInfo Resolve()
    {
        foreach (var id in new[] { "America/New_York", "Eastern Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.Utc; // last resort; ORB will key off UTC
    }

    public static DateTime ToEastern(long unixMs)
    {
        var utc = DateTimeOffset.FromUnixTimeMilliseconds(unixMs).UtcDateTime;
        return TimeZoneInfo.ConvertTimeFromUtc(utc, Eastern);
    }
}
