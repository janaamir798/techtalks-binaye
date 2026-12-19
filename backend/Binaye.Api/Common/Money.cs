using System.Globalization;
using System.Text.RegularExpressions;

namespace Binaye.Api.Common;

/// <summary>
/// Converts a typed dollar amount to integer cents. The amount arrives as TEXT ("200.00") because
/// text keeps exactly what was typed, so "10.005" can be refused instead of silently rounded.
/// </summary>
public static partial class Money
{
    // Up to 9 digits, then optionally a dot and 1 or 2 decimals. No sign, no commas, no letters.
    [GeneratedRegex(@"^[0-9]{1,9}(\.[0-9]{1,2})?$")]
    private static partial Regex DollarsPattern();

    /// <summary>"200" → 20000, "200.5" → 20050, "200.05" → 20005. False for anything else.</summary>
    public static bool TryParseDollars(string? text, out long cents)
    {
        cents = 0;
        text = text?.Trim() ?? "";
        if (!DollarsPattern().IsMatch(text)) return false;
        // decimal is exact for base-10 fractions (double is not), so × 100 is always a whole number.
        cents = (long)(decimal.Parse(text, CultureInfo.InvariantCulture) * 100m);
        return true;
    }

    /// <summary>1334 → "$13.34" (for messages).</summary>
    public static string Format(long cents) => string.Create(CultureInfo.InvariantCulture, $"${cents / 100m:N2}");
}
