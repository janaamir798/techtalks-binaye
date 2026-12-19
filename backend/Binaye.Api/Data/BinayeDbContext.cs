using Binaye.Api.Common;
using Binaye.Api.Domain;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Binaye.Api.Data;

/// <summary>
/// EF Core database context: maps the C# entities to SQL Server tables (TDD §4).
/// It inherits from IdentityUserContext so ASP.NET Core Identity can store users
/// (AspNetUsers + claims/logins/tokens tables). We don't need Identity's role tables
/// because the role is a simple column on the user.
/// </summary>
public class BinayeDbContext(DbContextOptions<BinayeDbContext> options, ICurrentUser currentUser)
    : IdentityUserContext<AppUser, Guid>(options)
{
    public DbSet<Building> Buildings => Set<Building>();
    public DbSet<Apartment> Apartments => Set<Apartment>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<BillingPeriod> BillingPeriods => Set<BillingPeriod>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();

    /// <summary>
    /// The building of the logged-in user, taken from the JWT. Used by the global query filters
    /// below. EF Core re-reads this property for every query, so each request only sees its own
    /// building. For anonymous requests it is null, so the filtered tables return nothing.
    /// </summary>
    public Guid? CurrentBuildingId => currentUser.BuildingId;

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        // Every building-owned table is filtered by the same building, so EF Core's warning about
        // "required navigation + query filter" cannot cause missing rows here.
        optionsBuilder.ConfigureWarnings(w =>
            w.Ignore(CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning));
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Store every enum as readable text ("Treasurer", "Charge", ...) instead of a number.
        configurationBuilder.Properties<UserRole>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<OccupantType>().HaveConversion<string>().HaveMaxLength(10);
        configurationBuilder.Properties<PeriodStatus>().HaveConversion<string>().HaveMaxLength(10);
        configurationBuilder.Properties<ExpenseCategory>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<ExpenseStatus>().HaveConversion<string>().HaveMaxLength(10);
        configurationBuilder.Properties<EntryType>().HaveConversion<string>().HaveMaxLength(10);
        configurationBuilder.Properties<PaymentMethod>().HaveConversion<string>().HaveMaxLength(15);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder); // Identity's own table configuration

        ConfigureBuildings(modelBuilder);
        ConfigureUsers(modelBuilder);
        ConfigureApartments(modelBuilder);
        ConfigureInvitations(modelBuilder);
        ConfigureBillingPeriods(modelBuilder);
        ConfigureExpenses(modelBuilder);
        ConfigureLedgerEntries(modelBuilder);

        // Financial and building data is never cascade-deleted (TDD §4: ON DELETE RESTRICT).
        foreach (var foreignKey in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
        {
            if (!foreignKey.IsOwnership && foreignKey.DeclaringEntityType.ClrType.Namespace == typeof(Building).Namespace)
                foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
        }
    }

    private static void ConfigureBuildings(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Building>(b =>
        {
            b.Property(x => x.Name).HasMaxLength(100).IsRequired();
            b.Property(x => x.City).HasMaxLength(60).IsRequired();
            b.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        });
    }

    private static void ConfigureUsers(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AppUser>(b =>
        {
            b.Property(x => x.FullName).HasMaxLength(100).IsRequired();
            b.Property(x => x.Email).IsRequired();
            b.HasOne<Building>().WithMany().HasForeignKey(x => x.BuildingId);
            b.HasOne<Apartment>().WithMany().HasForeignKey(x => x.ApartmentId);
            b.HasIndex(x => x.BuildingId);
            // Identity creates a normal index on the normalized email; TDD §4.2 wants it unique,
            // so even two simultaneous registrations cannot create the same account twice.
            b.HasIndex(x => x.NormalizedEmail).HasDatabaseName("EmailIndex").IsUnique()
                .HasFilter("[NormalizedEmail] IS NOT NULL");
            b.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Users_Role", "[Role] IN ('Treasurer', 'Resident')");
                // A resident always belongs to an apartment; the treasurer never does.
                t.HasCheckConstraint("CK_Users_RoleApartment",
                    "([Role] = 'Resident' AND [ApartmentId] IS NOT NULL) OR ([Role] = 'Treasurer' AND [ApartmentId] IS NULL)");
            });
            // Note: no global filter on users, because login must find a user before we know
            // their building. User queries are always scoped by hand in the services.
        });
    }

    private void ConfigureApartments(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Apartment>(b =>
        {
            b.Property(x => x.Number).HasMaxLength(10).IsRequired();
            b.Property(x => x.IsActive).HasDefaultValue(true);
            b.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
            b.HasOne<Building>().WithMany().HasForeignKey(x => x.BuildingId);
            b.HasIndex(x => new { x.BuildingId, x.Number }).IsUnique(); // "A" only once per building
            b.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Apartments_ShareUnits", "[ShareUnits] BETWEEN 1 AND 100");
                t.HasCheckConstraint("CK_Apartments_OccupantType", "[OccupantType] IN ('Owner', 'Tenant')");
            });
            b.HasQueryFilter(x => x.BuildingId == CurrentBuildingId);
        });
    }

    private void ConfigureInvitations(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Invitation>(b =>
        {
            b.Property(x => x.TokenHash).HasMaxLength(32).IsRequired();
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasOne(x => x.Apartment).WithMany().HasForeignKey(x => x.ApartmentId);
            b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedByUserId);
            // Invitations have no BuildingId column (TDD §4.4); filter through their apartment.
            b.HasQueryFilter(x => x.Apartment.BuildingId == CurrentBuildingId);
        });
    }

    private void ConfigureBillingPeriods(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BillingPeriod>(b =>
        {
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne<Building>().WithMany().HasForeignKey(x => x.BuildingId);
            b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ClosedByUserId);
            b.HasIndex(x => new { x.BuildingId, x.Year, x.Month }).IsUnique(); // one row per month
            b.ToTable(t =>
            {
                t.HasCheckConstraint("CK_BillingPeriods_Year", "[Year] BETWEEN 2024 AND 2100");
                t.HasCheckConstraint("CK_BillingPeriods_Month", "[Month] BETWEEN 1 AND 12");
                t.HasCheckConstraint("CK_BillingPeriods_Status", "[Status] IN ('Open', 'Closed')");
            });
            b.HasQueryFilter(x => x.BuildingId == CurrentBuildingId);
        });
    }

    private void ConfigureExpenses(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Expense>(b =>
        {
            b.Property(x => x.Vendor).HasMaxLength(100).IsRequired();
            b.Property(x => x.Description).HasMaxLength(250);
            b.Property(x => x.ReceiptFileName).HasMaxLength(64);
            b.Property(x => x.ReversalReason).HasMaxLength(200);
            b.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
            b.HasOne<Building>().WithMany().HasForeignKey(x => x.BuildingId);
            b.HasOne(x => x.BillingPeriod).WithMany().HasForeignKey(x => x.BillingPeriodId);
            b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedByUserId);
            b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ReversedByUserId);
            b.HasIndex(x => new { x.BillingPeriodId, x.Status }); // dues generation
            b.HasIndex(x => new { x.BuildingId, x.ExpenseDate }); // spending by category
            b.ToTable(t =>
            {
                // Max $100,000.00 per expense.
                t.HasCheckConstraint("CK_Expenses_Amount", "[AmountCents] > 0 AND [AmountCents] <= 10000000");
                t.HasCheckConstraint("CK_Expenses_Category",
                    "[Category] IN ('Cleaning', 'Elevator', 'WaterPump', 'Diesel', 'Repairs', 'Other')");
                t.HasCheckConstraint("CK_Expenses_Status", "[Status] IN ('Active', 'Reversed')");
                t.HasCheckConstraint("CK_Expenses_ReversalReason",
                    "[Status] = 'Active' OR [ReversalReason] IS NOT NULL");
            });
            b.HasQueryFilter(x => x.BuildingId == CurrentBuildingId);
        });
    }

    private void ConfigureLedgerEntries(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LedgerEntry>(b =>
        {
            b.Property(x => x.Description).HasMaxLength(200).IsRequired();
            b.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
            b.HasOne<Building>().WithMany().HasForeignKey(x => x.BuildingId);
            b.HasOne(x => x.Apartment).WithMany().HasForeignKey(x => x.ApartmentId);
            b.HasOne(x => x.Expense).WithMany().HasForeignKey(x => x.ExpenseId);
            b.HasOne<BillingPeriod>().WithMany().HasForeignKey(x => x.BillingPeriodId);
            b.HasOne<LedgerEntry>().WithMany().HasForeignKey(x => x.ReversesEntryId);
            b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedByUserId);

            // Statements and balances read an apartment's entries in date order.
            b.HasIndex(x => new { x.ApartmentId, x.EntryDate });

            // "Filtered" unique indexes only apply to the rows matching the WHERE clause:
            // an expense can be charged to an apartment only once...
            b.HasIndex(x => new { x.ExpenseId, x.ApartmentId }).IsUnique()
                .HasFilter("[EntryType] = 'Charge'")
                .HasDatabaseName("UX_LedgerEntries_OneChargePerExpenseApartment");
            // ...an entry can be reversed only once...
            b.HasIndex(x => x.ReversesEntryId).IsUnique()
                .HasFilter("[ReversesEntryId] IS NOT NULL");
            // ...and the same payment form submission is never recorded twice.
            b.HasIndex(x => x.ClientRequestId).IsUnique()
                .HasFilter("[ClientRequestId] IS NOT NULL");

            b.ToTable(t =>
            {
                // The trigger itself is created in the LedgerAppendOnly migration. EF Core has to know
                // about it, because SQL Server needs a slightly different INSERT on tables with triggers.
                t.HasTrigger("TR_LedgerEntries_AppendOnly");
                t.HasCheckConstraint("CK_LedgerEntries_AmountNotZero", "[AmountCents] <> 0");
                t.HasCheckConstraint("CK_LedgerEntries_EntryType", "[EntryType] IN ('Charge', 'Payment', 'Reversal')");
                t.HasCheckConstraint("CK_LedgerEntries_PaymentMethod",
                    "[PaymentMethod] IS NULL OR [PaymentMethod] IN ('Cash', 'BankTransfer')");
                // Shape of each entry type (TDD §4.7 "Validation"):
                t.HasCheckConstraint("CK_LedgerEntries_TypeRules",
                    "([EntryType] = 'Charge' AND [AmountCents] > 0 AND [ExpenseId] IS NOT NULL) OR " +
                    "([EntryType] = 'Payment' AND [AmountCents] < 0 AND [PaymentMethod] IS NOT NULL) OR " +
                    "([EntryType] = 'Reversal' AND [ReversesEntryId] IS NOT NULL)");
            });
            b.HasQueryFilter(x => x.BuildingId == CurrentBuildingId);
        });
    }
}
