using Binaye.Api.Domain;

namespace Binaye.Api.Services;

/// <summary>
/// One ledger entry, reduced to what the calculation needs.
/// <paramref name="Period"/> is the charged month for charges and their reversals,
/// and null for payments and payment reversals (TDD §4.7).
/// </summary>
public record LedgerLine(EntryType Type, long AmountCents, YearMonth? Period);

public enum MonthPaymentStatus { Paid, PartiallyPaid, Unpaid, NothingDue }

/// <summary>How one month stands: what was charged (after corrections), what was paid, what is left.</summary>
public record MonthStatus(YearMonth Period, long ChargedCents, long PaidCents, long RemainingCents, MonthPaymentStatus Status);

/// <summary>
/// BalanceCents: the sum of all entries (positive = owes money, negative = has a credit).
/// OutstandingCents / CreditCents: the same number split into "owes" and "credit" for display.
/// </summary>
public record AllocationResult(long BalanceCents, long OutstandingCents, long CreditCents, IReadOnlyList<MonthStatus> Months);

/// <summary>
/// The ledger maths for one apartment (TDD §2.2 "PaymentAllocator"). Pure functions, no database.
///
/// 1. Balance: the ledger is append-only, so the balance is simply the SUM of all signed entries.
///    Charge +3334, Payment −2000 → balance 1334 = $13.34 still owed.
///
/// 2. Month statuses (display only, PRD R4 "applied to the oldest unpaid month first"):
///    payments are NOT linked to a month in the database. Instead, all money paid is put in one
///    "pot" and poured into the months from oldest to newest, filling each before the next.
///    Example (TDD T-05): Oct owes 1334, Nov owes 3334, $20.00 paid:
///      pot 2000 → Oct takes 1334 (Paid) → 666 left → Nov takes 666 (Partially paid, 2668 left).
///    Because this is recalculated from the ledger every time, reversing a payment or a charge
///    automatically updates every month's status. Nothing has to be "re-applied".
/// </summary>
public static class PaymentAllocator
{
    /// <summary>The apartment's balance in cents: the sum of every ledger entry.</summary>
    public static long Balance(IEnumerable<LedgerLine> entries) => entries.Sum(e => e.AmountCents);

    public static AllocationResult Allocate(IReadOnlyCollection<LedgerLine> entries)
    {
        // What each month owes: its charges minus the reversals of those charges.
        var owedPerMonth = entries
            .Where(e => e.Period is not null)
            .GroupBy(e => e.Period!.Value)
            .OrderBy(g => g.Key) // oldest month first
            .Select(g => (Period: g.Key, Owed: g.Sum(e => e.AmountCents)))
            .ToList();

        // The pot of money paid: payments are negative, reversed payments add back a positive amount.
        long pot = Math.Max(0, -entries.Where(e => e.Period is null).Sum(e => e.AmountCents));

        var months = new List<MonthStatus>();
        foreach (var (period, owed) in owedPerMonth)
        {
            if (owed <= 0)
            {
                // Every charge of this month was reversed: nothing to pay.
                months.Add(new MonthStatus(period, 0, 0, 0, MonthPaymentStatus.NothingDue));
                continue;
            }

            long paid = Math.Min(pot, owed);
            pot -= paid;
            long remaining = owed - paid;
            var status = remaining == 0 ? MonthPaymentStatus.Paid
                       : paid > 0 ? MonthPaymentStatus.PartiallyPaid
                       : MonthPaymentStatus.Unpaid;
            months.Add(new MonthStatus(period, owed, paid, remaining, status));
        }

        long balance = Balance(entries);
        // Whatever is left in the pot after every month is filled is a credit. This can only happen
        // after a paid charge was reversed (TDD §10.2 "Credit balance after reversing...").
        return new AllocationResult(
            BalanceCents: balance,
            OutstandingCents: Math.Max(0, balance),
            CreditCents: Math.Max(0, -balance),
            Months: months);
    }
}
