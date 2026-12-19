using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Binaye.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Binaye.Tests.Infrastructure;

/// <summary>
/// Runs the real API in memory (same Program.cs, controllers, services, Identity) but points the
/// DbContext at a fresh throwaway LocalDB database, so integration tests never touch the dev data.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    /// <summary>Test-only signing key, so tests do not depend on the developer's user secrets.</summary>
    public const string TestSigningKey = "test-only-signing-key-0123456789-abcdefghijklmnop";

    /// <summary>High by default, because all tests share one "IP address" and log in a lot.</summary>
    public int AuthRequestsPerMinute { get; init; } = 100_000;

    public TestDatabase Database { get; } = new();

    public string ReceiptsFolder { get; } = Path.Combine(Path.GetTempPath(), $"Binaye_Test_{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration(config =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SigningKey"] = TestSigningKey,
                ["RateLimit:AuthRequestsPerMinute"] = AuthRequestsPerMinute.ToString(),
                ["Storage:ReceiptsPath"] = ReceiptsFolder
            }));

        builder.ConfigureTestServices(services =>
        {
            // Replace the app's database registration with one that uses the test database.
            services.RemoveAll<DbContextOptions<BinayeDbContext>>();
            services.AddDbContext<BinayeDbContext>(options => options.UseSqlServer(Database.ConnectionString));
        });
    }

    /// <summary>Registers a new treasurer + building and returns a client already sending its JWT.</summary>
    public async Task<(HttpClient Client, JsonElement User)> CreateTreasurerClientAsync()
    {
        var client = CreateClient();
        var email = $"t-{Guid.NewGuid():N}@example.test";
        const string password = "Secret123";
        (await client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "Test Treasurer",
            email,
            password,
            buildingName = "Test Building",
            city = "Zahle"
        })).EnsureSuccessStatusCode();

        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        login.EnsureSuccessStatusCode();
        var data = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", data.GetProperty("token").GetString());
        return (client, data.GetProperty("user"));
    }

    /// <summary>
    /// A client carrying a hand-made token signed with the test key, for roles that cannot be
    /// created through the API yet (e.g. a resident before invitations exist).
    /// </summary>
    public HttpClient CreateClientWithToken(string role, Guid buildingId, Guid? apartmentId = null)
    {
        var claims = new List<System.Security.Claims.Claim>
        {
            new("sub", Guid.NewGuid().ToString()),
            new("role", role),
            new("buildingId", buildingId.ToString())
        };
        if (apartmentId is Guid id) claims.Add(new("apartmentId", id.ToString()));
        var key = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(TestSigningKey));
        var token = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().WriteToken(
            new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(
                issuer: "Binaye.Api", audience: "Binaye.Web", claims: claims,
                expires: DateTime.UtcNow.AddHours(1),
                signingCredentials: new Microsoft.IdentityModel.Tokens.SigningCredentials(
                    key, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256)));

        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        Database.Dispose();
        if (Directory.Exists(ReceiptsFolder)) Directory.Delete(ReceiptsFolder, recursive: true);
    }
}
