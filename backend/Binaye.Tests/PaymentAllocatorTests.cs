using Binaye.Api.Domain;
using Binaye.Api.Services;

namespace Binaye.Tests;

/// <summary>
/// Story 5.1: ledger balance and "oldest month first" payment allocation (PRD R4, TDD T-05).
/// Pure unit tests over hand-built ledgers.
/// </summary>
public class PaymentAllocatorTests
{
    private static readonly YearMonth Oct = new(2026, 10);
    private static readonly YearMonth Nov = new(2026, 11);
    private static readonly YearMonth Dec = new(2026, 12);

    // Small helpers that build ledger lines the way the services will store them.
    private static LedgerLine Charge(YearMonth month, long cents) => new(EntryType.Charge, cents, month);
    private static LedgerLine ChargeReversal(YearMonth month, long cents) => new(EntryType.Reversal, -cents, month);
    private static LedgerLine Payment(long cents) => new(EntryType.Payment, -cents, null);
    private static LedgerLine PaymentReversal(long cents) => new(EntryType.Reversal, cents, null);

    private static MonthStatus Month(AllocationResult result, YearMonth period) =>
        result.Months.Single(m => m.Period == period);

    [Fact]
    public void Balance_is_the_sum_of_all_entries()
    {
        // TDD §4.7 example: Charge +3334, Payment −2000 → 1334 cents = $13.34.
        Assert.Equal(1334, PaymentAllocator.Balance([Charge(Nov, 3334), Payment(2000)]));
    }

    [Fact]
    public void Empty_ledger_has_zero_balance_and_no_months()
    {
        var result = PaymentAllocator.Allocate([]);

        Assert.Equal(0, result.BalanceCents);
        Assert.Empty(result.Months);
    }

    [Fact]
    public void PRD_R4_partial_payment_leaves_13_34_and_month_partially_paid()
    {
        var result = PaymentAllocator.Allocate([Charge(Nov, 3334), Payment(2000)]);

        Assert.Equal(1334, result.BalanceCents);
        Assert.Equal(1334, result.OutstandingCents);
        var nov = Month(result, Nov);
        Assert.Equal(MonthPaymentStatus.PartiallyPaid, nov.Status);
        Assert.Equal(2000, nov.PaidCents);
        Assert.Equal(1334, nov.RemainingCents);
    }

    [Fact]
    public void TDD_T05_payment_goes_to_the_oldest_month_first()
    {
        // Entries deliberately listed newest first: the order in the list must not matter.
        var result = PaymentAllocator.Allocate([Charge(Nov, 3334), Charge(Oct, 1334), Payment(2000)]);

        Assert.Equal(2668, result.BalanceCents);
        Assert.Equal(MonthPaymentStatus.Paid, Month(result, Oct).Status);
        var nov = Month(result, Nov);
        Assert.Equal(MonthPaymentStatus.PartiallyPaid, nov.Status);
        Assert.Equal(666, nov.PaidCents);
        Assert.Equal(2668, nov.RemainingCents);
        Assert.Equal([Oct, Nov], result.Months.Select(m => m.Period)); // oldest first
    }

    [Fact]
    public void PRD_section6_apartment_A_after_payment_and_expense_reversal()
    {
        // A: $33.34 cleaning + $3.34 repairs charged, paid $20.00, then the $10 repairs expense reversed.
        var result = PaymentAllocator.Allocate(
            [Charge(Nov, 3334), Charge(Nov, 334), Payment(2000), ChargeReversal(Nov, 334)]);

        Assert.Equal(1334, result.BalanceCents);
        var nov = Month(result, Nov);
        Assert.Equal(3334, nov.ChargedCents); // the reversed charge no longer counts
        Assert.Equal(MonthPaymentStatus.PartiallyPaid, nov.Status);
    }

    [Fact]
    public void PRD_section6_apartment_B_is_unpaid_33_33()
    {
        var result = PaymentAllocator.Allocate([Charge(Nov, 3333), Charge(Nov, 333), ChargeReversal(Nov, 333)]);

        Assert.Equal(3333, result.BalanceCents);
        Assert.Equal(MonthPaymentStatus.Unpaid, Month(result, Nov).Status);
    }

    [Fact]
    public void Reversing_a_payment_puts_the_month_back_to_unpaid()
    {
        var result = PaymentAllocator.Allocate([Charge(Nov, 3334), Payment(2000), PaymentReversal(2000)]);

        Assert.Equal(3334, result.BalanceCents);
        Assert.Equal(MonthPaymentStatus.Unpaid, Month(result, Nov).Status);
    }

    [Fact]
    public void Exact_payment_makes_the_month_paid_and_balance_zero()
    {
        var result = PaymentAllocator.Allocate([Charge(Nov, 3668), Payment(3668)]);

        Assert.Equal(0, result.BalanceCents);
        Assert.Equal(MonthPaymentStatus.Paid, Month(result, Nov).Status);
    }

    [Fact]
    public void Reversing_an_already_paid_charge_creates_a_credit()
    {
        // TDD §10.2 decision: A paid $36.68 in full, then the $10 expense ($3.34 share) was reversed.
        var result = PaymentAllocator.Allocate(
            [Charge(Nov, 3334), Charge(Nov, 334), Payment(3668), ChargeReversal(Nov, 334)]);

        Assert.Equal(-334, result.BalanceCents);
        Assert.Equal(0, result.OutstandingCents);
        Assert.Equal(334, result.CreditCents);
        Assert.Equal(MonthPaymentStatus.Paid, Month(result, Nov).Status);
    }

    [Fact]
    public void A_credit_is_used_for_the_next_month_like_a_payment()
    {
        var result = PaymentAllocator.Allocate(
            [Charge(Nov, 3668), Payment(3668), ChargeReversal(Nov, 334), Charge(Dec, 1000)]);

        Assert.Equal(666, result.BalanceCents);
        var dec = Month(result, Dec);
        Assert.Equal(MonthPaymentStatus.PartiallyPaid, dec.Status);
        Assert.Equal(334, dec.PaidCents);
    }

    [Fact]
    public void A_month_whose_charges_were_all_reversed_has_nothing_due()
    {
        var result = PaymentAllocator.Allocate([Charge(Nov, 334), ChargeReversal(Nov, 334)]);

        Assert.Equal(0, result.BalanceCents);
        Assert.Equal(MonthPaymentStatus.NothingDue, Month(result, Nov).Status);
    }

    /// <summary>
    /// 1,000 random ledgers: the month-by-month view always agrees with the plain balance:
    /// (sum of what is still owed per month) − credit = balance, and no month is over- or under-paid.
    /// </summary>
    [Fact]
    public void Thousand_random_ledgers_month_view_always_matches_the_balance()
    {
        var random = new Random(20261218);
        for (var run = 0; run < 1000; run++)
        {
            var entries = new List<LedgerLine>();
            long totalCharged = 0;
            for (var m = 1; m <= random.Next(1, 7); m++)
            {
                var month = new YearMonth(2026, m);
                for (var c = 0; c < random.Next(1, 4); c++)
                {
                    long cents = random.NextInt64(1, 50_000);
                    entries.Add(Charge(month, cents));
                    totalCharged += cents;
                    if (random.Next(5) == 0) { entries.Add(ChargeReversal(month, cents)); totalCharged -= cents; }
                }
            }
            // Payments never exceed what is owed at the time they are made (BR-06).
            long owed = totalCharged;
            while (owed > 0 && random.Next(3) > 0)
            {
                long pay = random.NextInt64(1, owed + 1);
                entries.Add(Payment(pay));
                owed -= pay;
            }

            var result = PaymentAllocator.Allocate(entries);

            Assert.Equal(entries.Sum(e => e.AmountCents), result.BalanceCents);
            Assert.Equal(result.BalanceCents, result.Months.Sum(m => m.RemainingCents) - result.CreditCents);
            Assert.All(result.Months, m => Assert.Equal(m.ChargedCents, m.PaidCents + m.RemainingCents));
        }
    }

    [Theory]
    [InlineData("2026-11", 2026, 11)]
    [InlineData("2025-01", 2025, 1)]
    public void YearMonth_parses_yyyy_MM(string text, int year, int month)
    {
        Assert.True(YearMonth.TryParse(text, out var parsed));
        Assert.Equal(new YearMonth(year, month), parsed);
        Assert.Equal(text, parsed.ToString());
    }

    [Theory]
    [InlineData("2026-13")]
    [InlineData("11-2026")]
    [InlineData("2026/11")]
    [InlineData("")]
    public void YearMonth_rejects_other_formats(string text)
    {
        Assert.False(YearMonth.TryParse(text, out _));
    }
}
