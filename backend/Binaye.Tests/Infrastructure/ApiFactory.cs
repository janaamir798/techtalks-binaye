using Binaye.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Binaye.Tests.Infrastructure;

/// <summary>
/// Runs the real API in memory (same Program.cs, controllers, services, Identity) but points the
/// DbContext at a fresh throwaway LocalDB database, so integration tests never touch the dev data.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public TestDatabase Database { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
            // Replace the app's database registration with one that uses the test database.
            services.RemoveAll<DbContextOptions<BinayeDbContext>>();
            services.AddDbContext<BinayeDbContext>(options => options.UseSqlServer(Database.ConnectionString));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) Database.Dispose();
    }
}
