using Binaye.Api.Domain;
using Binaye.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Api.Data;

/// <summary>
/// Creates the synthetic demo building (TDD §9.2). It runs only when asked for:
///     dotnet run --project Binaye.Api -- seed
/// It first applies any missing migrations, so the same command prepares an empty database.
/// Running it again changes nothing.
///
/// What it creates:
///   October 2026   closed and fully paid by everyone
///   November 2026  the end state of the PRD §6 test: A owes $13.34, B and C owe $33.33
///   December 2026  open, with two expenses, ready for "Generate dues"
/// </summary>
public class DemoSeeder(BinayeDbContext db, UserManager<AppUser> userManager)
{
    public const string TreasurerEmail = "treasurer@binaye.demo";
    public const string ResidentAEmail = "resident.a@binaye.demo";
    public const string ResidentBEmail = "resident.b@binaye.demo";
    public const string Password = "Demo2026"; // public on purpose: synthetic accounts listed in the README

    /// <summary>Returns false if the demo building was already there.</summary>
    public async Task<bool> RunAsync()
    {
        await db.Database.MigrateAsync();
        if (await userManager.FindByEmailAsync(TreasurerEmail) is not null) return false;

        // One transaction, so a failure halfway never leaves half a demo building behind.
        await using var transaction = await db.Database.BeginTransactionAsync();

        var building = new Building { Name = "Test Building", City = "Zahle" };
        var apartments = new[] { "A", "B", "C" }.Select(number => new Apartment
        {
            BuildingId = building.Id, Number = number, ShareUnits = 1,
            OccupantType = number == "B" ? OccupantType.Tenant : OccupantType.Owner
        }).ToList();
        db.Add(building);
        db.AddRange(apartments);
        await db.SaveChangesAsync();

        var treasurer = await CreateUserAsync(building, "Demo Treasurer", TreasurerEmail, null);
        await CreateUserAsync(building, "Demo Resident A", ResidentAEmail, apartments[0]);
        await CreateUserAsync(building, "Demo Resident B", ResidentBEmail, apartments[1]);

        var october = AddMonth(building, 10);
        var november = AddMonth(building, 11);
        var december = AddMonth(building, 12);

        // October: $150.00 in total = $50.00 each, paid in full.
        var octoberExpenses = new[]
        {
            AddExpense(october, treasurer, ExpenseCategory.Elevator, "Lift Co.", "Monthly maintenance", 9000, 6),
            AddExpense(october, treasurer, ExpenseCategory.Cleaning, "Clean Co.", null, 6000, 12)
        };
        CloseMonth(october, octoberExpenses, apartments, treasurer, new DateTime(2026, 10, 31, 16, 0, 0, DateTimeKind.Utc));
        foreach (var apartment in apartments)
            AddPayment(apartment, treasurer, 5000, new DateOnly(2026, 11, 3), PaymentMethod.BankTransfer);

        // November: exactly the PRD §6 test, including the $10.00 mistake and its correction.
        var cleaning = AddExpense(november, treasurer, ExpenseCategory.Cleaning, "Clean Co.", "Stairs and entrance", 10000, 5);
        var mistake = AddExpense(november, treasurer, ExpenseCategory.Repairs, "Fix It", "Door handle", 1000, 10);
        var charges = CloseMonth(november, [cleaning, mistake], apartments, treasurer, new DateTime(2026, 11, 30, 16, 0, 0, DateTimeKind.Utc));
        AddPayment(apartments[0], treasurer, 2000, new DateOnly(2026, 12, 2), PaymentMethod.Cash);
        ReverseExpense(mistake, charges, treasurer, "Entered by mistake", new DateTime(2026, 12, 4, 9, 0, 0, DateTimeKind.Utc));

        AddExpense(december, treasurer, ExpenseCategory.Diesel, "Bekaa Fuel", "Generator, 100 liters", 12550, 7);
        AddExpense(december, treasurer, ExpenseCategory.WaterPump, "Aqua Service", null, 4500, 11);

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }

    private async Task<AppUser> CreateUserAsync(Building building, string fullName, string email, Apartment? apartment)
    {
        var user = new AppUser
        {
            UserName = email, Email = email, FullName = fullName, BuildingId = building.Id,
            Role = apartment is null ? UserRole.Treasurer : UserRole.Resident, ApartmentId = apartment?.Id
        };
        var result = await userManager.CreateAsync(user, Password);
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
        return user;
    }

    private BillingPeriod AddMonth(Building building, int month)
    {
        var period = new BillingPeriod { BuildingId = building.Id, Year = 2026, Month = month };
        db.Add(period);
        return period;
    }

    private Expense AddExpense(BillingPeriod period, AppUser treasurer, ExpenseCategory category, string vendor,
        string? description, long cents, int day)
    {
        var date = new DateOnly(period.Year, period.Month, day);
        var expense = new Expense
        {
            BuildingId = period.BuildingId, BillingPeriodId = period.Id, Category = category, Vendor = vendor,
            Description = description, AmountCents = cents, ExpenseDate = date, CreatedByUserId = treasurer.Id,
            CreatedAt = date.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc)
        };
        db.Add(expense);
        return expense;
    }

    /// <summary>Uses the same split as the real "Generate dues", so the demo amounts are the real ones.</summary>
    private List<LedgerEntry> CloseMonth(BillingPeriod period, Expense[] expenses, List<Apartment> apartments,
        AppUser treasurer, DateTime closedAt)
    {
        var shares = apartments.Select(a => new ShareInput(a.Id, a.Number, a.ShareUnits)).ToList();
        var charges = DuesService.BuildCharges(expenses, shares, new YearMonth(period.Year, period.Month), treasurer.Id, closedAt);
        db.AddRange(charges);
        period.Status = PeriodStatus.Closed;
        period.ClosedAt = closedAt;
        period.ClosedByUserId = treasurer.Id;
        return charges;
    }

    private void AddPayment(Apartment apartment, AppUser treasurer, long cents, DateOnly paidOn, PaymentMethod method) =>
        db.Add(new LedgerEntry
        {
            BuildingId = apartment.BuildingId, ApartmentId = apartment.Id, EntryType = EntryType.Payment,
            AmountCents = -cents, PaymentMethod = method, ClientRequestId = Guid.NewGuid(),
            Description = "Payment received", EntryDate = paidOn, CreatedByUserId = treasurer.Id,
            CreatedAt = paidOn.ToDateTime(new TimeOnly(10, 0), DateTimeKind.Utc)
        });

    private void ReverseExpense(Expense expense, List<LedgerEntry> charges, AppUser treasurer, string reason, DateTime at)
    {
        expense.Status = ExpenseStatus.Reversed;
        expense.ReversalReason = reason;
        expense.ReversedAt = at;
        expense.ReversedByUserId = treasurer.Id;
        db.AddRange(charges.Where(c => c.ExpenseId == expense.Id).Select(c => new LedgerEntry
        {
            BuildingId = c.BuildingId, ApartmentId = c.ApartmentId, EntryType = EntryType.Reversal,
            AmountCents = -c.AmountCents, BillingPeriodId = c.BillingPeriodId, ExpenseId = c.ExpenseId,
            ReversesEntryId = c.Id, Description = reason, EntryDate = DateOnly.FromDateTime(at),
            CreatedByUserId = treasurer.Id, CreatedAt = at
        }));
    }
}
