namespace Binaye.Api.Domain;

/// <summary>
/// A building cost with an optional receipt photo (TDD §4.6).
/// Never edited or deleted: a mistake is fixed by reversing it (Status → Reversed).
/// </summary>
public class Expense
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BuildingId { get; set; }
    public Guid BillingPeriodId { get; set; }
    public BillingPeriod BillingPeriod { get; set; } = null!;

    public ExpenseCategory Category { get; set; }
    public string Vendor { get; set; } = "";
    public string? Description { get; set; }

    /// <summary>Money is always integer cents ($200.00 = 20000) to avoid rounding errors.</summary>
    public long AmountCents { get; set; }

    public DateOnly ExpenseDate { get; set; }

    /// <summary>Random server-side file name (never the uploaded name).</summary>
    public string? ReceiptFileName { get; set; }

    public ExpenseStatus Status { get; set; } = ExpenseStatus.Active;
    public string? ReversalReason { get; set; }

    // Who reversed it and when. Needed for the audit trail (TDD §7.2) when the expense is
    // reversed while its month is still open, because then no ledger entries exist to record it.
    public DateTime? ReversedAt { get; set; }
    public Guid? ReversedByUserId { get; set; }

    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
