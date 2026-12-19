using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Binaye.Api.Common;
using Binaye.Api.Domain;
using Binaye.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Tests;

/// <summary>Story 3.1 (API-07): record and list expenses.</summary>
public class ExpenseTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static Task<HttpResponseMessage> Add(HttpClient client, string amount, string date = "2026-11-05",
        string category = "Cleaning", string vendor = "Clean Co.") =>
        client.PostAsync("/api/expenses", new MultipartFormDataContent
        {
            { new StringContent(category), "category" },
            { new StringContent(vendor), "vendor" },
            { new StringContent(amount), "amount" },
            { new StringContent(date), "expenseDate" }
        });

    private static async Task<JsonElement> Data(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");

    private static async Task<JsonElement> Error(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error");

    private static async Task<JsonElement> List(HttpClient client, string period = "2026-11") =>
        await Data(await client.GetAsync($"/api/expenses?period={period}"));

    private static Guid BuildingId(JsonElement user) => user.GetProperty("buildingId").GetGuid();

    [Fact]
    public async Task First_expense_opens_the_month_and_the_total_counts_every_expense()
    {
        var (client, user) = await factory.CreateTreasurerClientAsync();

        var first = await Add(client, "200.00", category: "Elevator", vendor: "Lift Co.");
        await Add(client, "10.5");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(20000, (await Data(first)).GetProperty("amountCents").GetInt64());
        var list = await List(client);
        Assert.Equal("Open", list.GetProperty("periodStatus").GetString());
        Assert.Equal(21050, list.GetProperty("totalCents").GetInt64());
        Assert.Equal(2, list.GetProperty("expenses").GetArrayLength());
        using var db = factory.Database.CreateContext(BuildingId(user));
        Assert.Equal(1, await db.BillingPeriods.CountAsync()); // the second expense reused the month
        Assert.Equal(0, (await List(client, "2026-10")).GetProperty("totalCents").GetInt64());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0.00")]
    [InlineData("-5")]
    [InlineData("10.005")]
    [InlineData("1,000")]
    [InlineData("1e3")]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("100000.01")]
    public async Task Invalid_amounts_are_rejected_and_nothing_is_saved(string amount)
    {
        var (client, user) = await factory.CreateTreasurerClientAsync();

        var response = await Add(client, amount);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await Error(response);
        Assert.Equal("VALIDATION_ERROR", error.GetProperty("code").GetString());
        Assert.True(error.GetProperty("details").TryGetProperty("Amount", out _));
        using var db = factory.Database.CreateContext(BuildingId(user));
        Assert.False(await db.Expenses.AnyAsync());
        Assert.False(await db.BillingPeriods.AnyAsync());
    }

    [Fact]
    public async Task Invalid_date_or_category_is_rejected_but_today_is_allowed()
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();
        var today = BeirutClock.Today;

        Assert.Equal(HttpStatusCode.BadRequest, (await Add(client, "5", today.AddDays(1).ToString("yyyy-MM-dd"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Add(client, "5", "2023-12-31")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Add(client, "5", category: "Parties")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Add(client, "5", today.ToString("yyyy-MM-dd"))).StatusCode);
    }

    [Fact]
    public async Task Expense_in_a_closed_month_is_rejected_with_409()
    {
        var (client, user) = await factory.CreateTreasurerClientAsync();
        await Add(client, "100");
        using var db = factory.Database.CreateContext(BuildingId(user));
        await db.BillingPeriods.ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, PeriodStatus.Closed));

        var response = await Add(client, "50");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("PERIOD_CLOSED", (await Error(response)).GetProperty("code").GetString());
        var list = await List(client);
        Assert.Equal("Closed", list.GetProperty("periodStatus").GetString());
        Assert.Equal(10000, list.GetProperty("totalCents").GetInt64());
    }

    [Fact]
    public async Task Simultaneous_first_expenses_share_one_month()
    {
        var (client, user) = await factory.CreateTreasurerClientAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Add(client, "10")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        Assert.Equal(6000, (await List(client)).GetProperty("totalCents").GetInt64());
        using var db = factory.Database.CreateContext(BuildingId(user));
        Assert.Equal(1, await db.BillingPeriods.CountAsync());
    }

    [Fact]
    public async Task Residents_can_list_but_not_add_and_other_buildings_see_nothing()
    {
        var (treasurer, user) = await factory.CreateTreasurerClientAsync();
        var (otherTreasurer, _) = await factory.CreateTreasurerClientAsync();
        var resident = factory.CreateClientWithToken("Resident", BuildingId(user), Guid.NewGuid());
        await Add(treasurer, "100");

        Assert.Equal(10000, (await List(resident)).GetProperty("totalCents").GetInt64());
        Assert.Equal(HttpStatusCode.Forbidden, (await Add(resident, "5")).StatusCode);
        Assert.Equal(0, (await List(otherTreasurer)).GetProperty("expenses").GetArrayLength());
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await factory.CreateClient().GetAsync("/api/expenses?period=2026-11")).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?period=2026-13")]
    [InlineData("?period=11-2026")]
    public async Task Invalid_period_is_rejected(string query)
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/expenses" + query)).StatusCode);
    }
}
