using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Binaye.Api.Data;
using Binaye.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Binaye.Tests;

/// <summary>Story 7.1: the demo data, checked through the API with the demo accounts.</summary>
public class DemoSeederTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<bool> Seed()
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<DemoSeeder>().RunAsync();
    }

    private async Task<(HttpClient Client, JsonElement User)> Login(string email)
    {
        var client = factory.CreateClient();
        var session = await (await client.PostAsJsonAsync("/api/auth/login", new { email, password = DemoSeeder.Password })).Data();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());
        return (client, session.GetProperty("user"));
    }

    [Fact]
    public async Task Seeding_twice_creates_one_building_with_the_PRD_end_state()
    {
        Assert.True(await Seed());
        Assert.False(await Seed());

        var (treasurer, _) = await Login(DemoSeeder.TreasurerEmail);
        var summary = await (await treasurer.GetAsync("/api/building/summary?period=2026-11")).Data();
        Assert.Equal([1334, 3333, 3333], summary.GetProperty("apartmentBalances").EnumerateArray()
            .Select(a => a.GetProperty("balanceCents").GetInt64()));
        Assert.Equal(10000, summary.GetProperty("spentCents").GetInt64());
        Assert.Equal(15000, summary.GetProperty("collectedCents").GetInt64());

        var (residentA, user) = await Login(DemoSeeder.ResidentAEmail);
        var statement = await residentA.Statement(user.GetProperty("apartmentId").GetGuid());
        Assert.Equal(["Paid", "PartiallyPaid"], statement.GetProperty("months").EnumerateArray()
            .Select(m => m.GetProperty("status").GetString()));
        Assert.All(statement.GetProperty("entries").EnumerateArray(),
            e => Assert.True(e.GetProperty("runningBalanceCents").GetInt64() >= 0));

        // December is open and can be generated like any real month.
        var dues = await (await treasurer.Generate("2026-12")).Data();
        Assert.Equal(17050, dues.GetProperty("totalCents").GetInt64());
        await Login(DemoSeeder.ResidentBEmail);
    }
}
