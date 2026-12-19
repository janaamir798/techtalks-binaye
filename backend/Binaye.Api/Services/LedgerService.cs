using System.Data;
using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Data;
using Binaye.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Api.Services;

/// <summary>
/// Payments and corrections (PRD R4, TDD API-09, API-12, API-13). This class only ever ADDS ledger
/// entries. There is no update or delete method on purpose: the ledger is append-only (BR-05).
/// </summary>
public class LedgerService(BinayeDbContext db, ICurrentUser currentUser, PeriodLock periodLock)
{
    /// <summary>
    /// Records a full or partial payment, never more than what is owed (BR-06).
    /// The bool says whether a new payment was created (false = this form was already submitted).
    /// </summary>
    public async Task<(PaymentResponse Payment, bool Created)> RecordPaymentAsync(RecordPaymentRequest request)
    {
        var paidOn = request.PaidOn!.Value;
        if (paidOn > BeirutClock.Today)
            throw ApiException.Validation("PaidOn", "The date can't be in the future.");
        if (paidOn.Year < 2024)
            throw ApiException.Validation("PaidOn", "The date must be in 2024 or later.");

        var apartmentId = request.ApartmentId!.Value;
        long amountCents = request.AmountCents!.Value;

        // Serializable = the strictest isolation level: what we read (the balance) cannot change
        // before we commit, so two payments can't both be checked against the same old balance.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        // Lock the apartment's row first (the UPDATE changes nothing), so that two payments for the
        // same apartment take turns instead of blocking each other halfway. 0 rows = not in this building.
        int found = await db.Apartments.Where(a => a.Id == apartmentId)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.IsActive, a => a.IsActive));
        if (found == 0) throw ApiException.NotFound("Apartment not found.");

        // The same form sent twice (double click, or a retry after a lost connection): return the
        // payment that was already recorded instead of adding another one.
        var existing = await db.LedgerEntries.AsNoTracking()
            .SingleOrDefaultAsync(e => e.ClientRequestId == request.ClientRequestId);
        if (existing is not null)
            return (new PaymentResponse(existing.Id, existing.ApartmentId, -existing.AmountCents,
                await BalanceAsync(existing.ApartmentId)), false);

        long outstanding = Math.Max(0, await BalanceAsync(apartmentId));
        if (amountCents > outstanding)
            throw new ApiException(StatusCodes.Status422UnprocessableEntity, "PAYMENT_EXCEEDS_BALANCE",
                $"The payment is larger than the outstanding balance of {Money.Format(outstanding)}.",
                new { outstandingCents = outstanding });

        var entry = new LedgerEntry
        {
            BuildingId = currentUser.BuildingId!.Value,
            ApartmentId = apartmentId,
            EntryType = EntryType.Payment,
            AmountCents = -amountCents, // negative: it reduces what is owed
            PaymentMethod = request.Method,
            ClientRequestId = request.ClientRequestId,
            Description = string.IsNullOrWhiteSpace(request.Note) ? "Payment received" : request.Note.Trim(),
            EntryDate = paidOn,
            CreatedByUserId = currentUser.UserId!.Value
        };
        db.LedgerEntries.Add(entry);
        await db.SaveChangesAsync();
        long newBalance = await BalanceAsync(apartmentId);
        await transaction.CommitAsync();
        return (new PaymentResponse(entry.Id, apartmentId, amountCents, newBalance), true);
    }

    /// <summary>
    /// Cancels an expense: it stays visible as Reversed with its reason, and every charge it created
    /// gets an equal opposite entry, so balances return to what they were without it.
    /// </summary>
    public async Task<ReverseExpenseResponse> ReverseExpenseAsync(Guid expenseId, string reason)
    {
        reason = CleanReason(reason);
        await using var transaction = await db.Database.BeginTransactionAsync();

        var periodId = await db.Expenses.Where(e => e.Id == expenseId).Select(e => (Guid?)e.BillingPeriodId)
            .SingleOrDefaultAsync() ?? throw ApiException.NotFound("Expense not found.");
        // Without this lock, dues generated at the same moment could still charge the expense.
        await periodLock.AcquireAsync(periodId);

        var expense = await db.Expenses.SingleAsync(e => e.Id == expenseId);
        if (expense.Status == ExpenseStatus.Reversed) throw AlreadyReversed("expense");
        expense.Status = ExpenseStatus.Reversed;
        expense.ReversalReason = reason;
        expense.ReversedAt = DateTime.UtcNow;
        expense.ReversedByUserId = currentUser.UserId;

        var charges = await db.LedgerEntries.AsNoTracking().Include(e => e.Apartment)
            .Where(e => e.ExpenseId == expenseId && e.EntryType == EntryType.Charge)
            .ToListAsync();
        db.LedgerEntries.AddRange(charges.Select(charge => Opposite(charge, reason)));

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new ReverseExpenseResponse(expenseId, ExpenseStatus.Reversed, charges
            .OrderBy(c => c.Apartment.Number, ApartmentNumberComparer.Instance)
            .Select(c => new ApartmentAmount(c.Apartment.Number, -c.AmountCents))
            .ToList());
    }

    /// <summary>Cancels a payment entered by mistake: the apartment owes that money again.</summary>
    public async Task<ReversePaymentResponse> ReversePaymentAsync(Guid entryId, string reason)
    {
        reason = CleanReason(reason);
        var payment = await db.LedgerEntries.AsNoTracking().SingleOrDefaultAsync(e => e.Id == entryId)
            ?? throw ApiException.NotFound("Payment not found.");
        if (payment.EntryType != EntryType.Payment)
            throw new ApiException(StatusCodes.Status422UnprocessableEntity, "NOT_A_PAYMENT",
                "Only payments can be reversed here. To cancel a charge, reverse its expense.");
        if (await db.LedgerEntries.AnyAsync(e => e.ReversesEntryId == entryId))
            throw AlreadyReversed("payment");

        var reversal = Opposite(payment, reason);
        db.LedgerEntries.Add(reversal);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("IX_LedgerEntries_ReversesEntryId") == true)
        {
            // Two reversals at the same moment: the unique index lets only one in.
            throw AlreadyReversed("payment");
        }
        return new ReversePaymentResponse(reversal.Id, entryId, payment.ApartmentId, reversal.AmountCents,
            await BalanceAsync(payment.ApartmentId));
    }

    /// <summary>An apartment's balance is always the sum of its entries; it is never stored.</summary>
    private Task<long> BalanceAsync(Guid apartmentId) =>
        db.LedgerEntries.Where(e => e.ApartmentId == apartmentId).SumAsync(e => e.AmountCents);

    private LedgerEntry Opposite(LedgerEntry original, string reason) => new()
    {
        BuildingId = original.BuildingId,
        ApartmentId = original.ApartmentId,
        EntryType = EntryType.Reversal,
        AmountCents = -original.AmountCents,
        BillingPeriodId = original.BillingPeriodId,
        ExpenseId = original.ExpenseId,
        ReversesEntryId = original.Id,
        Description = reason,
        EntryDate = BeirutClock.Today,
        CreatedByUserId = currentUser.UserId!.Value
    };

    /// <summary>Spaces count towards the request's length check, so check again after trimming.</summary>
    private static string CleanReason(string reason)
    {
        reason = reason.Trim();
        return reason.Length >= 3 ? reason
            : throw ApiException.Validation("Reason", "The reason must be 3 to 200 characters long.");
    }

    private static ApiException AlreadyReversed(string what) =>
        new(StatusCodes.Status409Conflict, "ALREADY_REVERSED", $"This {what} has already been reversed.");
}
