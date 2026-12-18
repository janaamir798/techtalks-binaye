using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Binaye.Api.Services;
using Binaye.Tests.Infrastructure;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Tests;

/// <summary>Story 2.3 (API-06): create a single-use invitation link.</summary>
public class InvitationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<JsonElement> Data(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");

    private static async Task<Guid> AddApartment(HttpClient client, string number)
    {
        var response = await client.PostAsJsonAsync("/api/apartments",
            new { number, shareUnits = 1, occupantType = "Owner" });
        return (await Data(response)).GetProperty("id").GetGuid();
    }

    private static string TokenFromLink(string link) =>
        QueryHelpers.ParseQuery(new Uri(link).Query)["token"].ToString();

    [Fact]
    public async Task Creates_a_7_day_link_and_stores_only_the_token_hash()
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();
        var apartmentId = await AddApartment(client, "A");

        var response = await client.PostAsync($"/api/apartments/{apartmentId}/invitations", null);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var data = await Data(response);
        var link = data.GetProperty("link").GetString()!;
        Assert.StartsWith("http://localhost:5173/accept-invitation?token=", link);
        Assert.Equal("A", data.GetProperty("apartmentNumber").GetString());

        var token = TokenFromLink(link);
        Assert.Equal(32, WebEncoders.Base64UrlDecode(token).Length); // 32 random bytes

        using var db = factory.Database.CreateContext(buildingId: null);
        var stored = await db.Invitations.IgnoreQueryFilters()
            .SingleAsync(i => i.Id == data.GetProperty("invitationId").GetGuid());
        Assert.Equal(InvitationService.HashToken(token), stored.TokenHash); // the hash...
        Assert.Equal(32, stored.TokenHash.Length);                          // ...is a SHA-256 (32 bytes)
        Assert.Null(stored.UsedAt);
        Assert.InRange(stored.ExpiresAt - DateTime.UtcNow, TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1), TimeSpan.FromDays(7));
    }

    [Fact]
    public async Task Every_invitation_gets_a_different_token()
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();
        var apartmentId = await AddApartment(client, "A");

        var first = await Data(await client.PostAsync($"/api/apartments/{apartmentId}/invitations", null));
        var second = await Data(await client.PostAsync($"/api/apartments/{apartmentId}/invitations", null));

        Assert.NotEqual(first.GetProperty("link").GetString(), second.GetProperty("link").GetString());
    }

    [Fact]
    public async Task Apartment_of_another_building_returns_404()
    {
        var (treasurer1, _) = await factory.CreateTreasurerClientAsync();
        var (treasurer2, _) = await factory.CreateTreasurerClientAsync();
        var apartmentOfBuilding1 = await AddApartment(treasurer1, "A");

        var response = await treasurer2.PostAsync($"/api/apartments/{apartmentOfBuilding1}/invitations", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_apartment_returns_404()
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();

        var response = await client.PostAsync($"/api/apartments/{Guid.NewGuid()}/invitations", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Residents_cannot_create_invitations()
    {
        var (treasurer, user) = await factory.CreateTreasurerClientAsync();
        var apartmentId = await AddApartment(treasurer, "A");
        var resident = factory.CreateClientWithToken("Resident", user.GetProperty("buildingId").GetGuid(), apartmentId);

        var response = await resident.PostAsync($"/api/apartments/{apartmentId}/invitations", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
