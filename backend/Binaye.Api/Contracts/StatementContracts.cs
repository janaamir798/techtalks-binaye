using Binaye.Api.Domain;
using Binaye.Api.Services;

namespace Binaye.Api.Contracts;

/// <summary>An apartment's statement (API-14). Positive balance = owes money, negative = has a credit.</summary>
public record StatementResponse(
    Guid ApartmentId,
    string ApartmentNumber,
    long BalanceCents,
    long OutstandingCents,
    long CreditCents,
    IReadOnlyList<StatementMonth> Months,
    IReadOnlyList<StatementEntry> Entries);

public record StatementMonth(string Period, long ChargedCents, long PaidCents, long RemainingCents, MonthPaymentStatus Status);

/// <summary>One line of the statement, oldest first, with the balance after it.</summary>
public record StatementEntry(
    Guid Id,
    DateOnly Date,
    EntryType Type,
    string Description,
    long AmountCents,
    long RunningBalanceCents,
    string? Period,
    PaymentMethod? PaymentMethod,
    StatementExpense? Expense,
    Guid? ReversesEntryId,
    bool IsReversed);

/// <summary>The expense a charge (or its correction) comes from.</summary>
public record StatementExpense(Guid Id, ExpenseCategory Category, string Vendor, long AmountCents, bool HasReceipt);

/// <summary>API-15. ApartmentBalances is null for residents: other households' balances are private (BR-02).</summary>
public record BuildingSummaryResponse(
    string BuildingName,
    string Period,
    long SpentCents,
    long CollectedCents,
    IReadOnlyList<CategoryTotal> Categories,
    IReadOnlyList<ApartmentBalance>? ApartmentBalances);

public record CategoryTotal(ExpenseCategory Category, long AmountCents);

public record ApartmentBalance(Guid ApartmentId, string ApartmentNumber, bool IsActive, long BalanceCents);
