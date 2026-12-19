using System.ComponentModel.DataAnnotations;
using Binaye.Api.Domain;

namespace Binaye.Api.Contracts;

/// <summary>Form fields of POST /api/expenses (API-07). The billing month comes from ExpenseDate.</summary>
public class CreateExpenseRequest
{
    /// <summary>Cleaning, Elevator, WaterPump, Diesel, Repairs or Other.</summary>
    [Required]
    public ExpenseCategory? Category { get; set; }

    /// <summary>Who was paid.</summary>
    [Required, StringLength(100)]
    public string Vendor { get; set; } = "";

    [StringLength(250)]
    public string? Description { get; set; }

    /// <summary>US dollars as text with at most 2 decimals, e.g. "200.00".</summary>
    [Required]
    public string Amount { get; set; } = "";

    /// <summary>yyyy-MM-dd, not in the future.</summary>
    [Required]
    public DateOnly? ExpenseDate { get; set; }

    /// <summary>Optional JPG or PNG photo, up to 5 MB.</summary>
    public IFormFile? Receipt { get; set; }
}

/// <summary>One expense as shown to the treasurer and the residents.</summary>
public record ExpenseDto(
    Guid Id,
    ExpenseCategory Category,
    string Vendor,
    string? Description,
    long AmountCents,
    DateOnly ExpenseDate,
    ExpenseStatus Status,
    string? ReversalReason,
    bool HasReceipt);

/// <summary>
/// One month's expenses. TotalCents counts only Active ones; reversed expenses stay visible in the list.
/// A month with no expenses yet is reported as Open with an empty list.
/// </summary>
public record ExpenseListResponse(
    string Period,
    PeriodStatus PeriodStatus,
    long TotalCents,
    IReadOnlyList<ExpenseDto> Expenses);
