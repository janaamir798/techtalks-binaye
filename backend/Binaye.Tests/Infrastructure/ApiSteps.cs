using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Binaye.Tests.Infrastructure;

/// <summary>Short names for the API calls that many tests need to set up their scenario.</summary>
public static class ApiSteps
{
    /// <summary>The whole JSON body. Read as text first, so a test may look at the same response twice.</summary>
    public static async Task<JsonElement> Body(this HttpResponseMessage response) =>
        JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

    public static async Task<JsonElement> Data(this HttpResponseMessage response)
    {
        var body = await response.Body();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return body.GetProperty("data");
    }

    public static async Task AssertError(this HttpResponseMessage response, HttpStatusCode status, string code, string? message = null)
    {
        var error = (await response.Body()).GetProperty("error");
        Assert.Equal((status, code), (response.StatusCode, error.GetProperty("code").GetString()));
        if (message is not null) Assert.Equal(message, error.GetProperty("message").GetString());
    }

    public static async Task<Guid> AddApartment(this HttpClient client, string number, int units = 1) =>
        (await (await client.PostAsJsonAsync("/api/apartments",
            new { number, shareUnits = units, occupantType = "Owner" })).Data()).GetProperty("id").GetGuid();

    public static async Task<Guid> AddExpense(this HttpClient client, string amount, string date = "2026-11-05", string category = "Cleaning") =>
        (await (await client.PostExpense(amount, date, category)).Data()).GetProperty("id").GetGuid();

    public static Task<HttpResponseMessage> PostExpense(this HttpClient client, string amount, string date = "2026-11-05", string category = "Cleaning") =>
        client.PostAsync("/api/expenses", new MultipartFormDataContent
        {
            { new StringContent(category), "category" }, { new StringContent("Vendor"), "vendor" },
            { new StringContent(amount), "amount" }, { new StringContent(date), "expenseDate" }
        });

    public static Task<HttpResponseMessage> Generate(this HttpClient client, string period = "2026-11") =>
        client.PostAsync($"/api/periods/{period}/generate-dues", null);

    public static Task<HttpResponseMessage> Pay(this HttpClient client, Guid apartmentId, long amountCents,
        Guid? requestId = null, string paidOn = "2026-12-01") =>
        client.PostAsJsonAsync("/api/payments", new
        {
            clientRequestId = requestId ?? Guid.NewGuid(),
            apartmentId,
            amountCents,
            paidOn,
            method = "Cash"
        });

    public static Task<HttpResponseMessage> Reverse(this HttpClient client, string what, Guid id, string reason = "Entered by mistake") =>
        client.PostAsJsonAsync($"/api/{what}/{id}/reverse", new { reason });

    public static async Task<JsonElement> Statement(this HttpClient client, Guid apartmentId) =>
        await (await client.GetAsync($"/api/apartments/{apartmentId}/statement")).Data();

    public static async Task<long> Balance(this HttpClient client, Guid apartmentId) =>
        (await client.Statement(apartmentId)).GetProperty("balanceCents").GetInt64();
}
