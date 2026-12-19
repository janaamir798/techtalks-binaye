using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Data;
using Binaye.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Api.Services;

/// <summary>Billing months and dues generation (PRD R3, TDD API-10 and API-11).</summary>
public class DuesService(BinayeDbContext db, ICurrentUser currentUser, PeriodLock periodLock)
{
    /// <summary>All months that have expenses, newest first.</summary>
    public async Task<IReadOnlyList<PeriodDto>> ListAsync()
    {
        var periods = await db.BillingPeriods.AsNoTracking()
            .OrderByDescending(p => p.Year).ThenByDescending(p => p.Month)
            .Select(p => new
            {
                p.Year,
                p.Month,
                p.Status,
                p.ClosedAt,
                Total = db.Expenses.Where(e => e.BillingPeriodId == p.Id && e.Status == ExpenseStatus.Active)
                    .Sum(e => e.AmountCents)
            })
            .ToListAsync();
        return periods
            .Select(p => new PeriodDto(new YearMonth(p.Year, p.Month).ToString(), p.Status, p.Total, p.ClosedAt))
            .ToList();
    }

    /// <summary>
    /// Splits every active expense of the month between the active apartments and closes the month.
    /// Everything happens in one transaction: either all charges exist and the month is closed, or
    /// nothing changed.
    /// </summary>
    public async Task<GenerateDuesResponse> GenerateAsync(string periodText)
    {
        if (!YearMonth.TryParse(periodText, out var month))
            throw ApiException.Validation("Period", "Use the format yyyy-MM, for example 2026-11.");

        await using var transaction = await db.Database.BeginTransactionAsync();

        // A month without any expense has no row yet, which for the treasurer means "nothing to charge".
        var periodId = await db.BillingPeriods.Where(p => p.Year == month.Year && p.Month == month.Month)
            .Select(p => (Guid?)p.Id).SingleOrDefaultAsync() ?? throw NoExpenses();

        // Double click or two tabs: the second request waits here until the first one is finished,
        // then sees that the month is closed (TDD §4.9).
        if (await periodLock.AcquireAsync(periodId) == PeriodStatus.Closed)
            throw new ApiException(StatusCodes.Status409Conflict, "PERIOD_CLOSED",
                "Dues for this month have already been generated.");

        var expenses = await db.Expenses.AsNoTracking()
            .Where(e => e.BillingPeriodId == periodId && e.Status == ExpenseStatus.Active)
            .OrderBy(e => e.ExpenseDate).ThenBy(e => e.CreatedAt)
            .ToListAsync();
        if (expenses.Count == 0) throw NoExpenses();

        var apartments = await db.Apartments.AsNoTracking().Where(a => a.IsActive)
            .Select(a => new ShareInput(a.Id, a.Number, a.ShareUnits))
            .ToListAsync();
        if (apartments.Count == 0)
            throw new ApiException(StatusCodes.Status422UnprocessableEntity, "NO_APARTMENTS",
                "There are no active apartments to charge.");

        var now = DateTime.UtcNow;
        var charges = BuildCharges(expenses, apartments, month, currentUser.UserId!.Value, now);
        db.LedgerEntries.AddRange(charges);

        var period = await db.BillingPeriods.SingleAsync(p => p.Id == periodId);
        period.Status = PeriodStatus.Closed;
        period.ClosedAt = now;
        period.ClosedByUserId = currentUser.UserId;

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        var totals = apartments
            .OrderBy(a => a.Number, ApartmentNumberComparer.Instance)
            .Select(a => new ApartmentAmount(a.Number,
                charges.Where(c => c.ApartmentId == a.ApartmentId).Sum(c => c.AmountCents)))
            .ToList();
        return new GenerateDuesResponse(month.ToString(), totals.Sum(t => t.AmountCents), totals);
    }

    /// <summary>
    /// One Charge per (expense, apartment). Each expense is split on its own, so that reversing one
    /// expense later cancels exactly its own charges (TDD §10.2). No database access here.
    /// </summary>
    public static List<LedgerEntry> BuildCharges(IEnumerable<Expense> expenses, IReadOnlyList<ShareInput> apartments,
        YearMonth month, Guid userId, DateTime createdAt)
    {
        // Charges are dated the last day of their month, or today while that month is still running.
        var lastDay = new DateOnly(month.Year, month.Month, 1).AddMonths(1).AddDays(-1);
        var chargeDate = lastDay < BeirutClock.Today ? lastDay : BeirutClock.Today;

        var charges = new List<LedgerEntry>();
        foreach (var expense in expenses)
        {
            var parts = ShareSplitter.Split(expense.AmountCents, apartments);
            // Safety net (BR-03): stop everything if a single cent were ever lost or created.
            if (parts.Sum(p => p.AmountCents) != expense.AmountCents)
                throw new InvalidOperationException($"The parts of expense {expense.Id} do not add up to its amount.");

            charges.AddRange(parts
                .Where(p => p.AmountCents > 0) // e.g. 1 cent between 3 apartments: two owe nothing
                .Select(p => new LedgerEntry
                {
                    BuildingId = expense.BuildingId,
                    ApartmentId = p.ApartmentId,
                    EntryType = EntryType.Charge,
                    AmountCents = p.AmountCents,
                    BillingPeriodId = expense.BillingPeriodId,
                    ExpenseId = expense.Id,
                    Description = $"{expense.Category} - {expense.Vendor}",
                    EntryDate = chargeDate,
                    CreatedByUserId = userId,
                    CreatedAt = createdAt
                }));
        }
        return charges;
    }

    private static ApiException NoExpenses() =>
        new(StatusCodes.Status422UnprocessableEntity, "NO_EXPENSES", "There are no expenses to charge for this month.");
}
