using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Binaye.Tests.Infrastructure;

namespace Binaye.Tests;

/// <summary>Stories 6.1, 6.2 and 7.4, and the PRD §6 acceptance test through the API (T-06, T-07, T-11, T-12).</summary>
public class StatementTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    /// <summary>A real resident, created the real way: invitation link, then sign-up.</summary>
    private async Task<HttpClient> InviteResident(HttpClient treasurer, Guid apartmentId)
    {
        var link = (await (await treasurer.PostAsync($"/api/apartments/{apartmentId}/invitations", null)).Data())
            .GetProperty("link").GetString()!;
        var client = factory.CreateClient();
        var login = await (await client.PostAsJsonAsync("/api/auth/accept-invitation", new
        {
            token = link[(link.IndexOf("token=") + 6)..],
            fullName = "Test Resident",
            email = $"r-{Guid.NewGuid():N}@example.test",
            password = "Secret123"
        })).Data();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.GetProperty("token").GetString());
        return client;
    }

    [Fact]
    public async Task T12_PRD_section_6_acceptance_test()
    {
        var (treasurer, _) = await factory.CreateTreasurerClientAsync();
        var a = await treasurer.AddApartment("A");
        var b = await treasurer.AddApartment("B");
        var c = await treasurer.AddApartment("C");
        var residentA = await InviteResident(treasurer, a);
        await InviteResident(treasurer, b);
        async Task<(long, long, long)> Balances() =>
            (await treasurer.Balance(a), await treasurer.Balance(b), await treasurer.Balance(c));

        await treasurer.AddExpense("100.00", "2026-11-05");
        var repairs = await treasurer.AddExpense("10.00", "2026-11-10", "Repairs");
        await (await treasurer.Generate()).Data();
        Assert.Equal((3668, 3666, 3666), await Balances());

        await (await treasurer.Pay(a, 2000)).Data();
        Assert.Equal((1668, 3666, 3666), await Balances());
        await (await treasurer.Generate()).AssertError(HttpStatusCode.Conflict, "PERIOD_CLOSED");

        await (await treasurer.Reverse("expenses", repairs)).Data();
        Assert.Equal((1334, 3333, 3333), await Balances());

        var statement = await residentA.Statement(a);
        var entries = statement.GetProperty("entries").EnumerateArray().ToList();
        Assert.Equal([3334, 334, -2000, -334], entries.Select(e => e.GetProperty("amountCents").GetInt64()));
        Assert.Equal([3334, 3668, 1668, 1334], entries.Select(e => e.GetProperty("runningBalanceCents").GetInt64()));
        Assert.Equal(["Charge", "Charge", "Payment", "Reversal"], entries.Select(e => e.GetProperty("type").GetString()));
        Assert.Equal("Cleaning", entries[0].GetProperty("expense").GetProperty("category").GetString());
        Assert.Equal("Entered by mistake", entries[3].GetProperty("description").GetString());
        var month = statement.GetProperty("months")[0];
        Assert.Equal("PartiallyPaid", month.GetProperty("status").GetString());
        Assert.Equal((3334, 2000), (month.GetProperty("chargedCents").GetInt64(), month.GetProperty("paidCents").GetInt64()));

        // T-11: resident A can neither read B nor change anything.
        await (await residentA.GetAsync($"/api/apartments/{b}/statement")).AssertError(HttpStatusCode.Forbidden, "FORBIDDEN");
        await (await residentA.Pay(a, 100)).AssertError(HttpStatusCode.Forbidden, "FORBIDDEN");
        await (await residentA.Generate("2026-12")).AssertError(HttpStatusCode.Forbidden, "FORBIDDEN");
        await (await residentA.Reverse("expenses", repairs)).AssertError(HttpStatusCode.Forbidden, "FORBIDDEN");
        await (await residentA.Reverse("ledger-entries", entries[2].GetProperty("id").GetGuid())).AssertError(HttpStatusCode.Forbidden, "FORBIDDEN");
        await (await residentA.GetAsync("/api/periods")).AssertError(HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal((1334, 3333, 3333), await Balances());
    }

    [Fact]
    public async Task T07_another_buildings_data_is_not_found()
    {
        var (owner, _) = await factory.CreateTreasurerClientAsync();
        var a = await owner.AddApartment("A");
        var expense = await owner.AddExpense("10");
        await owner.Generate();
        var payment = (await (await owner.Pay(a, 500)).Data()).GetProperty("entryId").GetGuid();
        var (stranger, _) = await factory.CreateTreasurerClientAsync();

        await (await stranger.GetAsync($"/api/apartments/{a}/statement")).AssertError(HttpStatusCode.NotFound, "NOT_FOUND");
        await (await stranger.Pay(a, 100)).AssertError(HttpStatusCode.NotFound, "NOT_FOUND");
        await (await stranger.Reverse("expenses", expense)).AssertError(HttpStatusCode.NotFound, "NOT_FOUND");
        await (await stranger.Reverse("ledger-entries", payment)).AssertError(HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.Equal(0, (await (await stranger.GetAsync("/api/periods")).Data()).GetArrayLength());
        Assert.Equal(500, await owner.Balance(a));
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await factory.CreateClient().GetAsync($"/api/apartments/{a}/statement")).StatusCode);
    }

    [Fact]
    public async Task Summary_shows_categories_and_collected_money_and_balances_only_to_the_treasurer()
    {
        var (treasurer, _) = await factory.CreateTreasurerClientAsync();
        var a = await treasurer.AddApartment("A");
        await treasurer.AddApartment("B");
        await treasurer.AddExpense("100");
        await treasurer.AddExpense("20.50");
        await treasurer.AddExpense("300", category: "Diesel");
        var mistake = await treasurer.AddExpense("9", category: "Repairs");
        await treasurer.Reverse("expenses", mistake);
        await treasurer.Generate();
        await treasurer.Pay(a, 1000, paidOn: "2026-11-30");
        await treasurer.Pay(a, 500, paidOn: "2026-12-01");
        var wrong = (await (await treasurer.Pay(a, 700, paidOn: "2026-11-30")).Data()).GetProperty("entryId").GetGuid();
        await treasurer.Reverse("ledger-entries", wrong);
        var resident = await InviteResident(treasurer, a);

        var forTreasurer = await (await treasurer.GetAsync("/api/building/summary?period=2026-11")).Data();
        var forResident = await (await resident.GetAsync("/api/building/summary?period=2026-11")).Data();

        Assert.Equal(42050, forTreasurer.GetProperty("spentCents").GetInt64());
        Assert.Equal(1000, forTreasurer.GetProperty("collectedCents").GetInt64());
        Assert.Equal([("Diesel", 30000L), ("Cleaning", 12050L)], forTreasurer.GetProperty("categories").EnumerateArray()
            .Select(c => (c.GetProperty("category").GetString()!, c.GetProperty("amountCents").GetInt64())));
        Assert.Equal([21025 - 1500, 21025], forTreasurer.GetProperty("apartmentBalances").EnumerateArray()
            .Select(x => x.GetProperty("balanceCents").GetInt64()));
        Assert.Equal(42050, forResident.GetProperty("spentCents").GetInt64());
        Assert.Equal(JsonValueKind.Null, forResident.GetProperty("apartmentBalances").ValueKind);
        await (await treasurer.GetAsync("/api/building/summary?period=9999-12")).AssertError(HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }
}
