using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Data;
using Binaye.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Api.Services;

/// <summary>Read-only views of the ledger (PRD R5, TDD API-14 and API-15).</summary>
public class StatementService(BinayeDbContext db, ICurrentUser currentUser)
{
    /// <summary>Every charge, payment and correction of one apartment, with a running balance.</summary>
    public async Task<StatementResponse> GetStatementAsync(Guid apartmentId)
    {
        // Ownership check first, before touching the database: a resident gets the same 403 for any
        // apartment that isn't theirs, whether it exists or not.
        if (currentUser.Role != Roles.Treasurer && currentUser.ApartmentId != apartmentId)
            throw new ApiException(StatusCodes.Status403Forbidden, "FORBIDDEN", "You don't have access to this page.");

        // The treasurer may open any apartment of their building; others are filtered out → 404.
        var apartment = await db.Apartments.AsNoTracking().SingleOrDefaultAsync(a => a.Id == apartmentId)
            ?? throw ApiException.NotFound("Apartment not found.");

        var entries = await db.LedgerEntries.AsNoTracking().Include(e => e.Expense)
            .Where(e => e.ApartmentId == apartmentId)
            .OrderBy(e => e.EntryDate).ThenBy(e => e.CreatedAt)
            .ThenBy(e => e.Expense!.ExpenseDate).ThenBy(e => e.Expense!.CreatedAt)
            .ToListAsync();
        var months = await db.BillingPeriods.AsNoTracking()
            .ToDictionaryAsync(p => p.Id, p => new YearMonth(p.Year, p.Month));
        YearMonth? MonthOf(LedgerEntry e) => e.BillingPeriodId is Guid id ? months[id] : null;

        var allocation = PaymentAllocator.Allocate(
            entries.Select(e => new LedgerLine(e.EntryType, e.AmountCents, MonthOf(e))).ToList());

        var reversedIds = entries.Where(e => e.ReversesEntryId is not null).Select(e => e.ReversesEntryId!.Value).ToHashSet();
        long running = 0;
        var lines = new List<StatementEntry>();
        foreach (var e in entries)
        {
            running += e.AmountCents;
            lines.Add(new StatementEntry(e.Id, e.EntryDate, e.EntryType, e.Description, e.AmountCents, running,
                MonthOf(e)?.ToString(), e.PaymentMethod,
                e.Expense is Expense x
                    ? new StatementExpense(x.Id, x.Category, x.Vendor, x.AmountCents, x.ReceiptFileName is not null)
                    : null,
                e.ReversesEntryId, reversedIds.Contains(e.Id)));
        }

        return new StatementResponse(apartment.Id, apartment.Number,
            allocation.BalanceCents, allocation.OutstandingCents, allocation.CreditCents,
            allocation.Months.Select(m => new StatementMonth(
                m.Period.ToString(), m.ChargedCents, m.PaidCents, m.RemainingCents, m.Status)).ToList(),
            lines);
    }

    /// <summary>A month's spending by category and money collected; plus current balances for the treasurer.</summary>
    public async Task<BuildingSummaryResponse> GetSummaryAsync(string? periodText)
    {
        if (!YearMonth.TryParse(periodText, out var month) || month.Year is < 2024 or > 2100)
            throw ApiException.Validation("Period", "Use the format yyyy-MM, for example 2026-11.");
        var firstDay = new DateOnly(month.Year, month.Month, 1);
        var nextMonth = firstDay.AddMonths(1);

        var buildingName = await db.Buildings.Where(b => b.Id == currentUser.BuildingId).Select(b => b.Name).SingleAsync();

        var categories = await db.Expenses
            .Where(e => e.Status == ExpenseStatus.Active && e.ExpenseDate >= firstDay && e.ExpenseDate < nextMonth)
            .GroupBy(e => e.Category)
            .Select(g => new { Category = g.Key, Total = g.Sum(e => e.AmountCents) })
            .OrderByDescending(c => c.Total)
            .ToListAsync();

        // Payments dated in this month that were not reversed.
        long collected = -await db.LedgerEntries
            .Where(e => e.EntryType == EntryType.Payment && e.EntryDate >= firstDay && e.EntryDate < nextMonth
                        && !db.LedgerEntries.Any(r => r.ReversesEntryId == e.Id))
            .SumAsync(e => e.AmountCents);

        return new BuildingSummaryResponse(buildingName, month.ToString(), categories.Sum(c => c.Total), collected,
            categories.Select(c => new CategoryTotal(c.Category, c.Total)).ToList(),
            currentUser.Role == Roles.Treasurer ? await GetBalancesAsync() : null);
    }

    private async Task<IReadOnlyList<ApartmentBalance>> GetBalancesAsync()
    {
        var balances = await db.Apartments.AsNoTracking()
            .Select(a => new ApartmentBalance(a.Id, a.Number, a.IsActive,
                db.LedgerEntries.Where(e => e.ApartmentId == a.Id).Sum(e => e.AmountCents)))
            .ToListAsync();
        return balances.OrderBy(b => b.ApartmentNumber, ApartmentNumberComparer.Instance).ToList();
    }
}
