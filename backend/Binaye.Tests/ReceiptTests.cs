using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Binaye.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Tests;

/// <summary>Story 3.2 (API-08, TDD T-02 and T-08): receipt upload and download.</summary>
public class ReceiptTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly byte[] Jpg = [0xFF, 0xD8, 0xFF, 0xE0];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static byte[] FileOf(byte[] signature, int size)
    {
        var bytes = new byte[size];
        signature.CopyTo(bytes, 0);
        return bytes;
    }

    private static Task<HttpResponseMessage> Add(HttpClient client, byte[]? receipt, string fileName = "photo.jpg")
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent("Elevator"), "category" }, { new StringContent("Lift Co."), "vendor" },
            { new StringContent("200.00"), "amount" }, { new StringContent("2026-11-05"), "expenseDate" }
        };
        if (receipt is not null) form.Add(new ByteArrayContent(receipt), "receipt", fileName);
        return client.PostAsync("/api/expenses", form);
    }

    private static async Task<JsonElement> Data(HttpResponseMessage r) =>
        (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");

    [Fact]
    public async Task T02_one_MB_jpg_is_saved_and_a_resident_of_the_building_can_download_it()
    {
        var (treasurer, user) = await factory.CreateTreasurerClientAsync();
        var jpg = FileOf(Jpg, 1024 * 1024);

        var created = await Add(treasurer, jpg, "../../my receipt.jpg");

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var expense = await Data(created);
        Assert.True(expense.GetProperty("hasReceipt").GetBoolean());
        var url = $"/api/expenses/{expense.GetProperty("id").GetGuid()}/receipt";
        var buildingId = user.GetProperty("buildingId").GetGuid();
        var resident = factory.CreateClientWithToken("Resident", buildingId, Guid.NewGuid());
        var download = await resident.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("image/jpeg", download.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("nosniff", download.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(jpg, await download.Content.ReadAsByteArrayAsync());

        using var db = factory.Database.CreateContext(buildingId);
        Assert.Matches("^[0-9a-f]{32}\\.jpg$", (await db.Expenses.SingleAsync()).ReceiptFileName!);

        var (otherTreasurer, _) = await factory.CreateTreasurerClientAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await otherTreasurer.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Png_is_detected_by_content_even_with_a_wrong_name_and_receipt_is_optional()
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();

        var png = await Data(await Add(client, FileOf(Png, 100), "scan.jpg"));
        var none = await Data(await Add(client, null));

        var download = await client.GetAsync($"/api/expenses/{png.GetProperty("id").GetGuid()}/receipt");
        Assert.Equal("image/png", download.Content.Headers.ContentType!.MediaType);
        Assert.False(none.GetProperty("hasReceipt").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/expenses/{none.GetProperty("id").GetGuid()}/receipt")).StatusCode);
    }

    [Fact]
    public async Task T08_renamed_exe_empty_and_6_MB_files_are_rejected_and_nothing_is_saved()
    {
        var (client, user) = await factory.CreateTreasurerClientAsync();

        foreach (var bad in new[] { "MZ fake program"u8.ToArray(), [], FileOf(Jpg, 6 * 1024 * 1024) })
        {
            var response = await Add(client, bad);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.True((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error")
                .GetProperty("details").TryGetProperty("Receipt", out _));
        }

        using var db = factory.Database.CreateContext(user.GetProperty("buildingId").GetGuid());
        Assert.False(await db.Expenses.AnyAsync());
    }
}
