using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Data;
using Binaye.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Api.Services;

/// <summary>Building expenses (PRD R2, TDD API-07, API-08).</summary>
public class ExpenseService(BinayeDbContext db, ICurrentUser currentUser, ReceiptStorage receipts)
{
    private const long MaxAmountCents = 10_000_000; // $100,000.00, same limit as the database check

    /// <summary>The month's expenses, newest first, with the total of the active ones.</summary>
    public async Task<ExpenseListResponse> ListAsync(string? periodText)
    {
        if (!YearMonth.TryParse(periodText, out var month))
            throw ApiException.Validation("Period", "Use the format yyyy-MM, for example 2026-11.");

        var period = await FindPeriodAsync(month);
        if (period is null)
            return new ExpenseListResponse(month.ToString(), PeriodStatus.Open, 0, []);

        var expenses = await db.Expenses.AsNoTracking()
            .Where(e => e.BillingPeriodId == period.Id)
            .OrderByDescending(e => e.ExpenseDate).ThenByDescending(e => e.CreatedAt)
            .ToListAsync();

        long total = expenses.Where(e => e.Status == ExpenseStatus.Active).Sum(e => e.AmountCents);
        return new ExpenseListResponse(month.ToString(), period.Status, total, expenses.Select(ToDto).ToList());
    }

    /// <summary>Records an expense in the month of its date, opening that month if it is the first one.</summary>
    public async Task<ExpenseDto> CreateAsync(CreateExpenseRequest request)
    {
        long amountCents = ParseAmount(request.Amount);
        var date = request.ExpenseDate!.Value;
        if (date > BeirutClock.Today)
            throw ApiException.Validation("ExpenseDate", "The date can't be in the future.");
        if (date.Year < 2024)
            throw ApiException.Validation("ExpenseDate", "The date must be in 2024 or later.");

        var receipt = await ReadReceiptAsync(request.Receipt);

        var month = YearMonth.From(date);
        var period = await FindPeriodAsync(month) ?? await OpenPeriodAsync(month);

        await using var transaction = await db.Database.BeginTransactionAsync();

        // Check that the month is open AND lock its row until we commit. This UPDATE changes nothing
        // visible, but while we hold the lock nobody can close the month, so an expense can never
        // slip into a month at the same moment its dues are being generated (it would stay uncharged).
        int openRows = await db.BillingPeriods
            .Where(p => p.Id == period.Id && p.Status == PeriodStatus.Open)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.Status, PeriodStatus.Open));
        if (openRows == 0)
            throw new ApiException(StatusCodes.Status409Conflict, "PERIOD_CLOSED",
                $"The month {month} is closed because its dues have already been generated.");

        var expense = new Expense
        {
            BuildingId = currentUser.BuildingId!.Value, // from the token, never from the request
            BillingPeriodId = period.Id,
            Category = request.Category!.Value,
            Vendor = request.Vendor.Trim(),
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            AmountCents = amountCents,
            ExpenseDate = date,
            CreatedByUserId = currentUser.UserId!.Value
        };
        if (receipt is var (content, extension))
            expense.ReceiptFileName = await receipts.SaveAsync(content, extension);
        try
        {
            db.Expenses.Add(expense);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            // The database rolls back by itself, but the photo on disk has to be removed by hand.
            if (expense.ReceiptFileName is not null) receipts.Delete(expense.ReceiptFileName);
            throw;
        }
        return ToDto(expense);
    }

    /// <summary>API-08: the receipt photo. Another building's expense is simply "not found" (global filter).</summary>
    public async Task<(Stream Content, string ContentType, string DownloadName)> OpenReceiptAsync(Guid expenseId)
    {
        var expense = await db.Expenses.AsNoTracking().SingleOrDefaultAsync(e => e.Id == expenseId);
        var stream = expense?.ReceiptFileName is string fileName ? receipts.OpenRead(fileName) : null;
        if (stream is null) throw ApiException.NotFound("Receipt not found.");

        var extension = Path.GetExtension(expense!.ReceiptFileName!);
        return (stream, extension == ".png" ? "image/png" : "image/jpeg",
            $"receipt-{expense.ExpenseDate:yyyy-MM-dd}{extension}");
    }

    /// <summary>Checks the size and the real type of the upload BEFORE anything is saved.</summary>
    private static async Task<(byte[] Content, string Extension)?> ReadReceiptAsync(IFormFile? file)
    {
        if (file is null) return null;
        if (file.Length > ReceiptStorage.MaxBytes)
            throw ApiException.Validation("Receipt", "The receipt must be a JPG or PNG image of at most 5 MB.");

        using var memory = new MemoryStream();
        await file.CopyToAsync(memory);
        var content = memory.ToArray();
        var extension = ReceiptStorage.DetectExtension(content)
            ?? throw ApiException.Validation("Receipt", "The receipt must be a JPG or PNG image of at most 5 MB.");
        return (content, extension);
    }

    private static long ParseAmount(string text)
    {
        if (!Money.TryParseDollars(text, out var cents) || cents == 0)
            throw ApiException.Validation("Amount", "Enter an amount greater than $0 with at most 2 decimals, for example 200.00.");
        if (cents > MaxAmountCents)
            throw ApiException.Validation("Amount", "The amount can't be more than $100,000.00.");
        return cents;
    }

    private Task<BillingPeriod?> FindPeriodAsync(YearMonth month) =>
        db.BillingPeriods.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Year == month.Year && p.Month == month.Month);

    private async Task<BillingPeriod> OpenPeriodAsync(YearMonth month)
    {
        var period = new BillingPeriod
        {
            BuildingId = currentUser.BuildingId!.Value, Year = month.Year, Month = month.Month
        };
        db.BillingPeriods.Add(period);
        try
        {
            await db.SaveChangesAsync();
            return period;
        }
        catch (DbUpdateException ex)
            when (ex.InnerException?.Message.Contains("IX_BillingPeriods_BuildingId_Year_Month") == true)
        {
            // Two "first" expenses at the same moment: the unique index let one request create
            // the month, so this one simply uses the row that now exists.
            db.Entry(period).State = EntityState.Detached;
            return (await FindPeriodAsync(month))!;
        }
    }

    private static ExpenseDto ToDto(Expense e) => new(
        e.Id, e.Category, e.Vendor, e.Description, e.AmountCents, e.ExpenseDate,
        e.Status, e.ReversalReason, HasReceipt: e.ReceiptFileName is not null);
}
