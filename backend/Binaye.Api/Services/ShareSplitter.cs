namespace Binaye.Api.Services;

/// <summary>One apartment taking part in a split.</summary>
public record ShareInput(Guid ApartmentId, string Number, int ShareUnits);

/// <summary>That apartment's part of the amount, in cents.</summary>
public record ShareResult(Guid ApartmentId, string Number, long AmountCents);

/// <summary>
/// Splits an amount of money between apartments by share units, exactly to the cent
/// (PRD R3, BR-03; TDD §2.2 "ShareSplitter"). It is a pure function: same input, same output,
/// no database, which is what makes it easy to unit-test thoroughly.
///
/// The largest-remainder method, on the PRD example $100.00 = 10000 cents, A/B/C with 1 unit each:
///   1. Exact share of each apartment = 10000 × 1 / 3 = 3333.33… cents.
///   2. Everyone first gets the rounded-DOWN part: 3333 + 3333 + 3333 = 9999.
///   3. 10000 − 9999 = 1 cent is left over. Leftover cents go one at a time to the apartments
///      whose rounded-off part (the "remainder", .33… here) was largest.
///   4. All three remainders are equal (a tie), so the cent goes to the first apartment in
///      apartment-number order: A = 3334, B = 3333, C = 3333. Total = exactly 10000.
/// Everything is done with whole numbers (long), so no floating-point rounding can sneak in.
/// </summary>
public static class ShareSplitter
{
    public static IReadOnlyList<ShareResult> Split(long amountCents, IReadOnlyList<ShareInput> apartments)
    {
        if (amountCents <= 0)
            throw new ArgumentOutOfRangeException(nameof(amountCents), "The amount must be greater than zero.");
        if (apartments.Count == 0)
            throw new ArgumentException("At least one apartment is needed to split an amount.", nameof(apartments));
        if (apartments.Any(a => a.ShareUnits <= 0))
            throw new ArgumentException("Every apartment needs at least 1 share unit.", nameof(apartments));

        long totalUnits = apartments.Sum(a => (long)a.ShareUnits);

        // Steps 1–2: integer division gives the rounded-down part; "%" gives what was cut off.
        // (The remainder is in units of 1/totalUnits of a cent, so remainders can be compared directly.)
        var parts = apartments.Select(a =>
        {
            long exactTimesTotal = amountCents * a.ShareUnits;
            return new
            {
                Apartment = a,
                RoundedDown = exactTimesTotal / totalUnits,
                Remainder = exactTimesTotal % totalUnits
            };
        }).ToList();

        // Step 3: the cents that rounding down left over. Always fewer than the number of apartments.
        long leftoverCents = amountCents - parts.Sum(p => p.RoundedDown);

        // Step 4: who receives the leftover cents: largest remainder first, ties → lowest apartment number.
        var receivesExtraCent = parts
            .OrderByDescending(p => p.Remainder)
            .ThenBy(p => p.Apartment.Number, ApartmentNumberComparer.Instance)
            .Take((int)leftoverCents)
            .Select(p => p.Apartment)
            .ToHashSet();

        // Results come back in the same order the apartments were given.
        return parts
            .Select(p => new ShareResult(
                p.Apartment.ApartmentId,
                p.Apartment.Number,
                p.RoundedDown + (receivesExtraCent.Contains(p.Apartment) ? 1 : 0)))
            .ToList();
    }
}

/// <summary>
/// Sorts apartment numbers the way people read them: "2" before "10", "3A" before "3B", "A" before "B".
/// (Plain text sorting would put "10" before "2".) Used for the tie-break rule in PRD R3.
/// </summary>
public sealed class ApartmentNumberComparer : IComparer<string>
{
    public static readonly ApartmentNumberComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        x ??= ""; y ??= "";
        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsDigit(x[i]) && char.IsDigit(y[j]))
            {
                // Compare whole runs of digits as numbers: "10" vs "2" → 10 > 2.
                var xDigits = ReadRun(x, ref i, char.IsDigit).TrimStart('0');
                var yDigits = ReadRun(y, ref j, char.IsDigit).TrimStart('0');
                int byNumber = xDigits.Length != yDigits.Length
                    ? xDigits.Length.CompareTo(yDigits.Length)
                    : string.CompareOrdinal(xDigits, yDigits);
                if (byNumber != 0) return byNumber;
            }
            else
            {
                int byChar = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
                if (byChar != 0) return byChar;
                i++; j++;
            }
        }
        int byLength = (x.Length - i).CompareTo(y.Length - j);
        return byLength != 0 ? byLength : string.CompareOrdinal(x, y);
    }

    private static string ReadRun(string s, ref int index, Func<char, bool> predicate)
    {
        int start = index;
        while (index < s.Length && predicate(s[index])) index++;
        return s[start..index];
    }
}
