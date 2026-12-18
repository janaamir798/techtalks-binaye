using Binaye.Api.Services;

namespace Binaye.Tests;

/// <summary>
/// Story 4.1 / TDD test T-03: the largest-remainder split is exact to the cent.
/// These are pure unit tests: no database, no HTTP, they run in milliseconds.
/// </summary>
public class ShareSplitterTests
{
    private static ShareInput Apt(string number, int units) => new(Guid.NewGuid(), number, units);

    /// <summary>Runs the split and returns "number → cents" for easy assertions.</summary>
    private static Dictionary<string, long> Split(long amountCents, params ShareInput[] apartments) =>
        ShareSplitter.Split(amountCents, apartments).ToDictionary(r => r.Number, r => r.AmountCents);

    [Fact]
    public void PRD_example_100_dollars_between_3_equal_apartments()
    {
        var result = Split(10000, Apt("A", 1), Apt("B", 1), Apt("C", 1));

        Assert.Equal(3334, result["A"]);
        Assert.Equal(3333, result["B"]);
        Assert.Equal(3333, result["C"]);
    }

    [Fact]
    public void PRD_example_10_dollars_between_3_equal_apartments()
    {
        // The $10.00 repairs expense of the PRD §6 acceptance test: A gets the extra cent ($3.34).
        var result = Split(1000, Apt("A", 1), Apt("B", 1), Apt("C", 1));

        Assert.Equal(new long[] { 334, 333, 333 }, new[] { result["A"], result["B"], result["C"] });
    }

    [Fact]
    public void Unequal_units_split_proportionally()
    {
        // PRD R1 example: A = 2 units (50%), B and C = 1 unit (25% each).
        var result = Split(20000, Apt("A", 2), Apt("B", 1), Apt("C", 1));

        Assert.Equal(10000, result["A"]);
        Assert.Equal(5000, result["B"]);
        Assert.Equal(5000, result["C"]);
    }

    [Fact]
    public void Tie_goes_to_lowest_apartment_number_whatever_the_input_order()
    {
        var result = Split(10000, Apt("C", 1), Apt("B", 1), Apt("A", 1));

        Assert.Equal(3334, result["A"]);
        Assert.Equal(3333, result["C"]);
    }

    [Fact]
    public void Largest_remainder_wins_before_apartment_number()
    {
        // 100 cents, A = 1 unit, B = 2 units → exact shares 33.33 and 66.67.
        // Rounded down: 33 + 66 = 99, 1 cent left. B's cut-off part (.67) is larger than A's (.33),
        // so B gets the cent even though "A" comes first alphabetically.
        var result = Split(100, Apt("A", 1), Apt("B", 2));

        Assert.Equal(33, result["A"]);
        Assert.Equal(67, result["B"]);
    }

    [Fact]
    public void Apartment_numbers_are_ordered_like_numbers_not_like_text()
    {
        // Tie between "10" and "2": "2" comes first in apartment-number order, so it gets the cent.
        var result = Split(3, Apt("10", 1), Apt("2", 1));

        Assert.Equal(2, result["2"]);
        Assert.Equal(1, result["10"]);
    }

    [Fact]
    public void Fewer_cents_than_apartments()
    {
        var result = Split(2, Apt("A", 1), Apt("B", 1), Apt("C", 1));

        Assert.Equal(new long[] { 1, 1, 0 }, new[] { result["A"], result["B"], result["C"] });
    }

    [Fact]
    public void A_single_apartment_pays_everything()
    {
        Assert.Equal(12345, Split(12345, Apt("A", 7))["A"]);
    }

    [Fact]
    public void Results_keep_the_input_order_and_ids()
    {
        var input = new[] { Apt("B", 1), Apt("A", 1) };

        var result = ShareSplitter.Split(100, input);

        Assert.Equal(input.Select(a => a.ApartmentId), result.Select(r => r.ApartmentId));
    }

    /// <summary>
    /// T-03 "1,000 random amounts and unit sets": the parts ALWAYS add up exactly to the amount,
    /// and each part is the exact proportional share rounded down or up by at most one cent.
    /// A fixed seed makes the "random" cases the same on every run, so a failure is reproducible.
    /// </summary>
    [Fact]
    public void Thousand_random_splits_always_add_up_exactly()
    {
        var random = new Random(20261218);
        for (var run = 0; run < 1000; run++)
        {
            long amount = random.NextInt64(1, 10_000_001); // $0.01 .. $100,000.00 (TDD max)
            var apartments = Enumerable.Range(1, random.Next(1, 100))
                .Select(n => Apt(n.ToString(), random.Next(1, 101)))
                .ToArray();
            long totalUnits = apartments.Sum(a => (long)a.ShareUnits);

            var result = ShareSplitter.Split(amount, apartments);

            Assert.Equal(amount, result.Sum(r => r.AmountCents));
            for (var i = 0; i < apartments.Length; i++)
            {
                long roundedDown = amount * apartments[i].ShareUnits / totalUnits;
                Assert.InRange(result[i].AmountCents, roundedDown, roundedDown + 1);
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void Amount_must_be_positive(long amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ShareSplitter.Split(amount, [Apt("A", 1)]));
    }

    [Fact]
    public void Needs_at_least_one_apartment_with_positive_units()
    {
        Assert.Throws<ArgumentException>(() => ShareSplitter.Split(100, []));
        Assert.Throws<ArgumentException>(() => ShareSplitter.Split(100, [Apt("A", 0)]));
    }

    [Theory]
    [InlineData("2", "10")]
    [InlineData("A", "B")]
    [InlineData("3A", "3B")]
    [InlineData("3B", "4A")]
    [InlineData("a", "B")]   // case-insensitive
    [InlineData("9", "A")]   // digits before letters
    public void ApartmentNumberComparer_orders_naturally(string first, string second)
    {
        Assert.True(ApartmentNumberComparer.Instance.Compare(first, second) < 0);
        Assert.True(ApartmentNumberComparer.Instance.Compare(second, first) > 0);
    }
}
