namespace Binaye.Api.Domain;

/// <summary>
/// One immutable money movement for one apartment (TDD §4.7). This is the heart of the design:
/// an apartment's balance is simply the SUM of its entries' AmountCents.
///   Charge   +3334  (A's share of the cleaning expense)
///   Payment  -2000  (A paid $20.00)
///   Balance   1334  = $13.34 still owed
/// Entries are append-only: never updated, never deleted. Corrections are new Reversal entries.
/// </summary>
public class LedgerEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BuildingId { get; set; }
    public Guid ApartmentId { get; set; }
    public Apartment Apartment { get; set; } = null!;

    public EntryType EntryType { get; set; }

    /// <summary>Signed cents: positive increases what is owed, negative decreases it.</summary>
    public long AmountCents { get; set; }

    /// <summary>Set for charges and their reversals: the month that was charged.</summary>
    public Guid? BillingPeriodId { get; set; }

    /// <summary>Set for charges and their reversals: the expense the charge comes from.</summary>
    public Guid? ExpenseId { get; set; }
    public Expense? Expense { get; set; }

    /// <summary>For a Reversal: the entry it cancels. Unique, so an entry can be reversed only once.</summary>
    public Guid? ReversesEntryId { get; set; }

    /// <summary>Required for payments.</summary>
    public PaymentMethod? PaymentMethod { get; set; }

    /// <summary>Idempotency key sent by the browser with each payment form submission.
    /// Unique, so a double click cannot record the same payment twice.</summary>
    public Guid? ClientRequestId { get; set; }

    /// <summary>Text shown in the statement (expense name, payment note or reversal reason).</summary>
    public string Description { get; set; } = "";

    public DateOnly EntryDate { get; set; }

    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
