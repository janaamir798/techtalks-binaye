using Binaye.Api.Domain;
using Binaye.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Tests;

/// <summary>
/// Story 1.2: the database itself refuses invalid data (second line of defence after the
/// service validation), and the building filter hides other buildings' rows.
/// </summary>
public class DatabaseConstraintTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    [Fact]
    public void Duplicate_apartment_number_in_same_building_is_rejected()
    {
        var (building, _) = database.SeedBuilding();
        using var db = database.CreateContext(building.Id);
        db.Apartments.Add(new Apartment { BuildingId = building.Id, Number = "A", ShareUnits = 1 });
        db.Apartments.Add(new Apartment { BuildingId = building.Id, Number = "A", ShareUnits = 2 });

        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
    }

    [Fact]
    public void Same_apartment_number_in_two_buildings_is_allowed()
    {
        var (building1, _) = database.SeedBuilding("Building 1");
        var (building2, _) = database.SeedBuilding("Building 2");
        using var db = database.CreateContext(building1.Id);
        db.Apartments.Add(new Apartment { BuildingId = building1.Id, Number = "A", ShareUnits = 1 });
        db.Apartments.Add(new Apartment { BuildingId = building2.Id, Number = "A", ShareUnits = 1 });

        db.SaveChanges(); // no exception
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Share_units_outside_1_to_100_are_rejected(int units)
    {
        var (building, _) = database.SeedBuilding();
        using var db = database.CreateContext(building.Id);
        db.Apartments.Add(new Apartment { BuildingId = building.Id, Number = "X", ShareUnits = units });

        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-500)]
    [InlineData(10_000_001)] // more than $100,000.00
    public void Expense_amount_out_of_range_is_rejected(long amountCents)
    {
        var (building, treasurer) = database.SeedBuilding();
        using var db = database.CreateContext(building.Id);
        var period = new BillingPeriod { BuildingId = building.Id, Year = 2026, Month = 11 };
        db.BillingPeriods.Add(period);
        db.Expenses.Add(NewExpense(building.Id, period.Id, treasurer.Id, amountCents));

        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
    }

    [Fact]
    public void An_expense_cannot_be_charged_twice_to_the_same_apartment()
    {
        var (building, treasurer) = database.SeedBuilding();
        using var db = database.CreateContext(building.Id);
        var apartment = new Apartment { BuildingId = building.Id, Number = "A", ShareUnits = 1 };
        var period = new BillingPeriod { BuildingId = building.Id, Year = 2026, Month = 11 };
        var expense = NewExpense(building.Id, period.Id, treasurer.Id, 10000);
        db.AddRange(apartment, period, expense);
        db.SaveChanges();

        db.LedgerEntries.Add(NewCharge(building.Id, apartment.Id, expense, treasurer.Id, 3334));
        db.LedgerEntries.Add(NewCharge(building.Id, apartment.Id, expense, treasurer.Id, 3334));

        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
    }

    [Fact]
    public void A_payment_with_a_positive_amount_is_rejected()
    {
        var (building, treasurer) = database.SeedBuilding();
        using var db = database.CreateContext(building.Id);
        var apartment = new Apartment { BuildingId = building.Id, Number = "A", ShareUnits = 1 };
        db.Apartments.Add(apartment);
        db.LedgerEntries.Add(new LedgerEntry
        {
            BuildingId = building.Id, ApartmentId = apartment.Id, EntryType = EntryType.Payment,
            AmountCents = +2000, // payments must be negative
            PaymentMethod = PaymentMethod.Cash, Description = "Payment",
            EntryDate = new DateOnly(2026, 12, 1), CreatedByUserId = treasurer.Id
        });

        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
    }

    [Fact]
    public void Building_filter_hides_other_buildings_rows()
    {
        var (building1, _) = database.SeedBuilding("Building 1");
        var (building2, _) = database.SeedBuilding("Building 2");
        using (var setup = database.CreateContext(building1.Id))
        {
            setup.Apartments.Add(new Apartment { BuildingId = building1.Id, Number = "B1-A", ShareUnits = 1 });
            setup.Apartments.Add(new Apartment { BuildingId = building2.Id, Number = "B2-A", ShareUnits = 1 });
            setup.SaveChanges();
        }

        using var asBuilding1 = database.CreateContext(building1.Id);
        using var anonymous = database.CreateContext(buildingId: null);

        var visible = asBuilding1.Apartments.Select(a => a.Number).ToList();
        Assert.Contains("B1-A", visible);
        Assert.DoesNotContain("B2-A", visible);
        Assert.Empty(anonymous.Apartments.ToList());
    }

    private static Expense NewExpense(Guid buildingId, Guid periodId, Guid userId, long amountCents) => new()
    {
        BuildingId = buildingId, BillingPeriodId = periodId, Category = ExpenseCategory.Cleaning,
        Vendor = "Clean Co.", AmountCents = amountCents, ExpenseDate = new DateOnly(2026, 11, 5),
        CreatedByUserId = userId
    };

    private static LedgerEntry NewCharge(Guid buildingId, Guid apartmentId, Expense expense, Guid userId, long cents) => new()
    {
        BuildingId = buildingId, ApartmentId = apartmentId, EntryType = EntryType.Charge, AmountCents = cents,
        ExpenseId = expense.Id, BillingPeriodId = expense.BillingPeriodId, Description = "Cleaning",
        EntryDate = new DateOnly(2026, 11, 30), CreatedByUserId = userId
    };
}
