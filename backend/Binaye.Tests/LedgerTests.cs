using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Binaye.Tests.Infrastructure;

namespace Binaye.Tests;

/// <summary>Stories 5.2, 5.3 and 5.4 (API-12, API-09, API-13; TDD T-05, T-10).</summary>
public class LedgerTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    /// <summary>A building with one apartment "A" that owes the given amount for November.</summary>
    private async Task<(HttpClient Client, Guid Apartment, Guid Expense)> ApartmentOwing(string amount)
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();
        var apartment = await client.AddApartment("A");
        var expense = await client.AddExpense(amount);
        await (await client.Generate()).Data();
        return (client, apartment, expense);
    }

    [Fact]
    public async Task T05_a_payment_fills_the_oldest_month_first()
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();
        var a = await client.AddApartment("A");
        await client.AddExpense("13.34", "2026-10-05");
        await client.AddExpense("33.34", "2026-11-05");
        await client.Generate("2026-11"); // generated out of order on purpose
        await client.Generate("2026-10");

        var payment = await client.Pay(a, 2000);

        Assert.Equal(HttpStatusCode.Created, payment.StatusCode);
        Assert.Equal(2668, (await payment.Data()).GetProperty("newBalanceCents").GetInt64());
        var months = (await client.Statement(a)).GetProperty("months").EnumerateArray().ToList();
        Assert.Equal(["2026-10", "2026-11"], months.Select(m => m.GetProperty("period").GetString()));
        Assert.Equal(["Paid", "PartiallyPaid"], months.Select(m => m.GetProperty("status").GetString()));
        Assert.Equal(666, months[1].GetProperty("paidCents").GetInt64());
    }

    [Fact]
    public async Task T10_the_same_form_twice_records_one_payment_and_too_much_is_refused()
    {
        var (client, a, _) = await ApartmentOwing("33.34");
        var requestId = Guid.NewGuid();

        var first = await client.Pay(a, 2000, requestId);
        var second = await client.Pay(a, 2000, requestId);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.OK), (first.StatusCode, second.StatusCode));
        Assert.Equal((await first.Data()).GetProperty("entryId").GetGuid(), (await second.Data()).GetProperty("entryId").GetGuid());
        Assert.Equal(1334, await client.Balance(a));

        var tooMuch = await client.Pay(a, 1335);
        await tooMuch.AssertError(HttpStatusCode.UnprocessableEntity, "PAYMENT_EXCEEDS_BALANCE",
            "The payment is larger than the outstanding balance of $13.34.");
        Assert.Equal(1334, (await tooMuch.Body()).GetProperty("error")
            .GetProperty("details").GetProperty("outstandingCents").GetInt64());
        Assert.Equal(1334, await client.Balance(a));
    }

    [Fact]
    public async Task Parallel_payments_never_exceed_the_balance()
    {
        var (client, a, _) = await ApartmentOwing("30");

        var different = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.Pay(a, 2000)));

        Assert.Equal(1, different.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(4, different.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));
        Assert.Equal(1000, await client.Balance(a));

        var doubleClick = Guid.NewGuid();
        var same = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => client.Pay(a, 400, doubleClick)));
        Assert.Equal(1, same.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(3, same.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(600, await client.Balance(a));
    }

    [Fact]
    public async Task Invalid_payments_are_rejected()
    {
        var (client, a, _) = await ApartmentOwing("30");

        Assert.Equal(HttpStatusCode.BadRequest, (await client.Pay(a, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.Pay(a, -5)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.Pay(a, 100, paidOn: "2090-01-01")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/payments",
            new { apartmentId = a, amountCents = 100, paidOn = "2026-12-01", method = "Cash" })).StatusCode); // no clientRequestId
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/payments", new
            { clientRequestId = Guid.NewGuid(), apartmentId = a, amountCents = 100, paidOn = "2026-12-01", method = "Cheque" })).StatusCode);
        await (await client.Pay(Guid.NewGuid(), 100)).AssertError(HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.Equal(3000, await client.Balance(a));
    }

    [Fact]
    public async Task Reversing_a_charged_expense_cancels_its_charges_once()
    {
        var (client, a, expense) = await ApartmentOwing("10");

        var result = await (await client.Reverse("expenses", expense, "Duplicate entry")).Data();

        Assert.Equal("Reversed", result.GetProperty("status").GetString());
        Assert.Equal(-1000, result.GetProperty("reversalEntries")[0].GetProperty("amountCents").GetInt64());
        Assert.Equal(0, await client.Balance(a));
        var listed = (await (await client.GetAsync("/api/expenses?period=2026-11")).Data()).GetProperty("expenses")[0];
        Assert.Equal("Duplicate entry", listed.GetProperty("reversalReason").GetString());

        await (await client.Reverse("expenses", expense)).AssertError(HttpStatusCode.Conflict, "ALREADY_REVERSED");
        Assert.Equal(0, await client.Balance(a));
    }

    [Fact]
    public async Task Reversing_an_expense_in_an_open_month_creates_no_entries()
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();
        await client.AddApartment("A");
        var expense = await client.AddExpense("10");

        var result = await (await client.Reverse("expenses", expense)).Data();

        Assert.Equal(0, result.GetProperty("reversalEntries").GetArrayLength());
    }

    [Fact]
    public async Task Reversing_a_paid_expense_leaves_a_credit_and_blocks_new_payments()
    {
        var (client, a, expense) = await ApartmentOwing("10");
        await (await client.Pay(a, 1000)).Data();
        await (await client.Reverse("expenses", expense)).Data();

        var statement = await client.Statement(a);

        Assert.Equal(-1000, statement.GetProperty("balanceCents").GetInt64());
        Assert.Equal(1000, statement.GetProperty("creditCents").GetInt64());
        await (await client.Pay(a, 1)).AssertError(HttpStatusCode.UnprocessableEntity, "PAYMENT_EXCEEDS_BALANCE",
            "The payment is larger than the outstanding balance of $0.00.");
    }

    [Fact]
    public async Task A_payment_is_reversed_once_and_charges_or_corrections_cannot_be_reversed_directly()
    {
        var (client, a, _) = await ApartmentOwing("30");
        var payment = (await (await client.Pay(a, 2000)).Data()).GetProperty("entryId").GetGuid();

        await (await client.Reverse("ledger-entries", payment, "  ")).AssertError(HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        var attempts = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => client.Reverse("ledger-entries", payment, "Wrong apartment")));

        Assert.Equal(1, attempts.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(2, attempts.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(3000, await client.Balance(a));
        var entries = (await client.Statement(a)).GetProperty("entries").EnumerateArray().ToList();
        var original = entries.Single(e => e.GetProperty("type").GetString() == "Payment");
        var correction = entries.Single(e => e.GetProperty("type").GetString() == "Reversal");
        Assert.True(original.GetProperty("isReversed").GetBoolean());
        Assert.Equal("Wrong apartment", correction.GetProperty("description").GetString());
        Assert.Equal(payment, correction.GetProperty("reversesEntryId").GetGuid());

        var charge = entries.Single(e => e.GetProperty("type").GetString() == "Charge");
        foreach (var entry in new[] { charge, correction })
            await (await client.Reverse("ledger-entries", entry.GetProperty("id").GetGuid()))
                .AssertError(HttpStatusCode.UnprocessableEntity, "NOT_A_PAYMENT");
    }
}
