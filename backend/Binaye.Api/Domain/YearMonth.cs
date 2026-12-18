using System.Globalization;

namespace Binaye.Api.Domain;

/// <summary>
/// A month such as November 2026, written "2026-11" in URLs and JSON (TDD §5: period=yyyy-MM).
/// Comparable, so months can be sorted oldest first.
/// </summary>
public readonly record struct YearMonth(int Year, int Month) : IComparable<YearMonth>
{
    public int CompareTo(YearMonth other) => (Year, Month).CompareTo((other.Year, other.Month));

    public override string ToString() => $"{Year:D4}-{Month:D2}";

    /// <summary>Parses "yyyy-MM" (e.g. "2026-11"). Returns false for anything else.</summary>
    public static bool TryParse(string? text, out YearMonth result)
    {
        result = default;
        if (!DateTime.TryParseExact(text, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return false;
        result = new YearMonth(date.Year, date.Month);
        return true;
    }

    public static YearMonth From(DateOnly date) => new(date.Year, date.Month);
}
