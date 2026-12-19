using System.ComponentModel.DataAnnotations;
using Binaye.Api.Domain;

namespace Binaye.Api.Contracts;

/// <summary>Body of POST /api/payments (API-12).</summary>
public class RecordPaymentRequest
{
    /// <summary>A new random ID per form submission. Sending the same one twice records one payment.</summary>
    [Required]
    public Guid? ClientRequestId { get; set; }

    [Required]
    public Guid? ApartmentId { get; set; }

    [Required, Range(1, long.MaxValue, ErrorMessage = "The amount must be greater than $0.")]
    public long? AmountCents { get; set; }

    /// <summary>yyyy-MM-dd, not in the future.</summary>
    [Required]
    public DateOnly? PaidOn { get; set; }

    /// <summary>"Cash" or "BankTransfer".</summary>
    [Required]
    public PaymentMethod? Method { get; set; }

    [StringLength(200)]
    public string? Note { get; set; }
}

public record PaymentResponse(Guid EntryId, Guid ApartmentId, long AmountCents, long NewBalanceCents);

/// <summary>Body of both reverse endpoints (API-09, API-13).</summary>
public class ReverseRequest
{
    [Required(ErrorMessage = "A reason is required.")]
    [StringLength(200, MinimumLength = 3, ErrorMessage = "The reason must be 3 to 200 characters long.")]
    public string Reason { get; set; } = "";
}

/// <summary>ReversalEntries is empty when the month was still open, because nothing had been charged yet.</summary>
public record ReverseExpenseResponse(Guid ExpenseId, ExpenseStatus Status, IReadOnlyList<ApartmentAmount> ReversalEntries);

public record ReversePaymentResponse(Guid ReversalEntryId, Guid ReversedEntryId, Guid ApartmentId, long AmountCents, long NewBalanceCents);
