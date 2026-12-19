namespace Binaye.Api.Common;

/// <summary>
/// "Today" in Lebanon. The hosted server runs on UTC, which is 2-3 hours behind Beirut, so using the
/// server's date would refuse a correct "today" entered just after midnight as being in the future.
/// </summary>
public static class BeirutClock
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Beirut");

    public static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone));
}
