using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Binaye.Tests.Infrastructure;

namespace Binaye.Tests;

/// <summary>Stories 4.2, 4.3 and 2.2 (API-11, API-10, API-05; TDD T-04, T-09).</summary>
public class DuesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static long[] Amounts(JsonElement dues) =>
        dues.GetProperty("charges").EnumerateArray().Select(c => c.GetProperty("amountCents").GetInt64()).ToArray();

    [Fact]
    public async Task T04_100_and_10_dollars_are_split_3668_3666_3666_and_the_month_closes()
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();
        foreach (var number in new[] { "C", "A", "B" }) await client.AddApartment(number);
        await client.AddExpense("100.00");
        await client.AddExpense("10.00", category: "Repairs");

        var dues = await (await client.Generate()).Data();

        Assert.Equal([3668, 3666, 3666], Amounts(dues));
        Assert.Equal(11000, dues.GetProperty("totalCents").GetInt64());
        var month = (await (await client.GetAsync("/api/periods")).Data()).EnumerateArray().Single();
        Assert.Equal("2026-11", month.GetProperty("period").GetString());
        Assert.Equal("Closed", month.GetProperty("status").GetString());
        Assert.Equal(11000, month.GetProperty("totalCents").GetInt64());
        Assert.NotEqual(JsonValueKind.Null, month.GetProperty("closedAt").ValueKind);

        await (await client.Generate()).AssertError(HttpStatusCode.Conflict, "PERIOD_CLOSED",
            "Dues for this month have already been generated.");
        await (await client.PostExpense("5")).AssertError(HttpStatusCode.Conflict, "PERIOD_CLOSED");
    }

    [Fact]
    public async Task Months_without_active_expenses_or_apartments_are_refused_and_stay_open()
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();
        const string message = "There are no expenses to charge for this month.";
        await (await client.Generate()).AssertError(HttpStatusCode.UnprocessableEntity, "NO_EXPENSES", message);

        var expense = await client.AddExpense("10");
        await (await client.Generate()).AssertError(HttpStatusCode.UnprocessableEntity, "NO_APARTMENTS");

        await client.AddApartment("A");
        await (await client.Reverse("expenses", expense)).Data();
        await (await client.Generate()).AssertError(HttpStatusCode.UnprocessableEntity, "NO_EXPENSES", message);
        await (await client.Generate("2026-13")).AssertError(HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        await client.AddExpense("20"); // still open after the refusals
        Assert.Equal([2000], Amounts(await (await client.Generate()).Data()));
    }

    [Fact]
    public async Task T09_parallel_generate_calls_charge_the_month_exactly_once()
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();
        var apartment = await client.AddApartment("A");
        await client.AddExpense("100");

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.Generate()));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(10000, await client.Balance(apartment));
    }

    [Fact]
    public async Task Expenses_added_or_reversed_while_dues_are_generated_are_never_half_charged()
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();
        var apartment = await client.AddApartment("A");
        await client.AddExpense("100");
        var mistake = await client.AddExpense("7");

        await Task.WhenAll(client.PostExpense("50"), client.Reverse("expenses", mistake), client.Generate(), client.PostExpense("30"));

        // Whatever the order was, the apartment owes exactly the month's active expenses.
        var list = await (await client.GetAsync("/api/expenses?period=2026-11")).Data();
        Assert.Equal("Closed", list.GetProperty("periodStatus").GetString());
        Assert.Equal(list.GetProperty("totalCents").GetInt64(), await client.Balance(apartment));
    }

    [Fact]
    public async Task Updated_units_and_inactive_apartments_only_affect_months_not_generated_yet()
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();
        var a = await client.AddApartment("A");
        var b = await client.AddApartment("B");
        await client.AddExpense("100", "2026-10-05");
        await client.Generate("2026-10");
        Task<HttpResponseMessage> Put(HttpClient c, Guid id, int units, bool active) =>
            c.PutAsJsonAsync($"/api/apartments/{id}", new { shareUnits = units, occupantType = "Tenant", isActive = active });

        var updated = await (await Put(client, a, 3, true)).Data();
        Assert.Equal(75m, updated.GetProperty("sharePercent").GetDecimal());
        Assert.Equal("Tenant", updated.GetProperty("occupantType").GetString());
        Assert.Equal(5000, await client.Balance(a)); // October unchanged

        await client.AddExpense("100");
        Assert.Equal([7500, 2500], Amounts(await (await client.Generate()).Data()));

        await (await Put(client, b, 1, false)).Data();
        await client.AddExpense("100", "2026-12-01");
        Assert.Equal([10000], Amounts(await (await client.Generate("2026-12")).Data()));
        Assert.Equal(7500, await client.Balance(b)); // still owes October and November

        Assert.Equal(HttpStatusCode.BadRequest, (await Put(client, a, 0, true)).StatusCode);
        var (other, _) = await factory.CreateTreasurerClientAsync();
        await (await Put(other, a, 9, false)).AssertError(HttpStatusCode.NotFound, "NOT_FOUND");
    }
}
