using Binaye.Api.Common;
using Binaye.Api.Data;
using Binaye.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Tests.Infrastructure;

/// <summary>A fake "logged-in user" so tests can choose which building the DbContext filters on.</summary>
public class FakeCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; }
    public string? Role { get; set; }
    public Guid? BuildingId { get; set; }
    public Guid? ApartmentId { get; set; }
}

/// <summary>
/// Creates a brand-new, uniquely named LocalDB database with all migrations applied,
/// and deletes it when the test class is finished. Tests run against real SQL Server,
/// so check constraints and unique indexes are really enforced.
/// </summary>
public sealed class TestDatabase : IDisposable
{
    // LocalDB on a developer's computer. GitHub Actions runs on Linux, where LocalDB doesn't exist,
    // so there BINAYE_TEST_SQL points to a SQL Server container instead.
    private static readonly string Server = Environment.GetEnvironmentVariable("BINAYE_TEST_SQL")
        ?? "Server=(localdb)\\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True";

    public string ConnectionString { get; } = $"{Server};Database=Binaye_Test_{Guid.NewGuid():N}";

    public TestDatabase()
    {
        using var db = CreateContext(buildingId: null);
        db.Database.Migrate();
    }

    /// <summary>A DbContext that behaves as if a user of <paramref name="buildingId"/> is logged in.</summary>
    public BinayeDbContext CreateContext(Guid? buildingId) =>
        new(new DbContextOptionsBuilder<BinayeDbContext>().UseSqlServer(ConnectionString).Options,
            new FakeCurrentUser { BuildingId = buildingId });

    /// <summary>Inserts a building and its treasurer, returning both (needed by most rows' foreign keys).</summary>
    public (Building Building, AppUser Treasurer) SeedBuilding(string name = "Test Building")
    {
        var building = new Building { Name = name, City = "Zahle" };
        var email = $"treasurer-{Guid.NewGuid():N}@example.test";
        var treasurer = new AppUser
        {
            Email = email, NormalizedEmail = email.ToUpperInvariant(),
            UserName = email, NormalizedUserName = email.ToUpperInvariant(),
            FullName = "Test Treasurer", Role = UserRole.Treasurer, BuildingId = building.Id
        };
        using var db = CreateContext(building.Id);
        db.Buildings.Add(building);
        db.Users.Add(treasurer);
        db.SaveChanges();
        return (building, treasurer);
    }

    public void Dispose()
    {
        using var db = CreateContext(buildingId: null);
        db.Database.EnsureDeleted();
    }
}
