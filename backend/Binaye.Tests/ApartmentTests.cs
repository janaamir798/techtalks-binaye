using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Binaye.Tests.Infrastructure;

namespace Binaye.Tests;

/// <summary>Story 2.1 (API-04, TDD T-01): add and list apartments.</summary>
public class ApartmentTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static Task<HttpResponseMessage> Add(HttpClient client, string number, int units, string occupant = "Owner") =>
        client.PostAsJsonAsync("/api/apartments", new { number, shareUnits = units, occupantType = occupant });

    private static async Task<JsonElement> Data(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");

    private static async Task<string> ErrorCode(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetProperty("code").GetString()!;

    [Fact]
    public async Task PRD_R1_example_A2_B1_C1_shows_50_25_25_percent()
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();
        // Added out of order on purpose: the list must come back in apartment-number order.
        Assert.Equal(HttpStatusCode.Created, (await Add(client, "C", 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Add(client, "A", 2)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Add(client, "B", 1, "Tenant")).StatusCode);

        var list = await Data(await client.GetAsync("/api/apartments"));

        Assert.Equal(4, list.GetProperty("totalActiveShareUnits").GetInt32());
        var apartments = list.GetProperty("apartments").EnumerateArray().ToList();
        Assert.Equal(["A", "B", "C"], apartments.Select(a => a.GetProperty("number").GetString()));
        Assert.Equal([50m, 25m, 25m], apartments.Select(a => a.GetProperty("sharePercent").GetDecimal()));
        Assert.Equal("Tenant", apartments[1].GetProperty("occupantType").GetString());
    }

    [Fact]
    public async Task Equal_thirds_show_33_33_percent()
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();
        await Add(client, "A", 1); await Add(client, "B", 1); await Add(client, "C", 1);

        var apartments = (await Data(await client.GetAsync("/api/apartments"))).GetProperty("apartments");

        Assert.All(apartments.EnumerateArray(), a => Assert.Equal(33.33m, a.GetProperty("sharePercent").GetDecimal()));
    }

    [Theory]
    [InlineData("A")]
    [InlineData("a")]  // case-insensitive
    [InlineData(" A ")] // spaces trimmed
    public async Task Duplicate_number_is_rejected_with_409(string duplicate)
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();
        await Add(client, "A", 1);

        var response = await Add(client, duplicate, 1);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("DUPLICATE_APARTMENT_NUMBER", await ErrorCode(response));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task Share_units_outside_1_to_100_are_rejected(int units)
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();

        var response = await Add(client, "A", units);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_ERROR", await ErrorCode(response));
    }

    [Fact]
    public async Task Invalid_occupant_type_is_rejected()
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();

        var response = await Add(client, "A", 1, "Landlord");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Each_treasurer_only_sees_their_own_building()
    {
        var (treasurer1, _) = await factory.CreateTreasurerClientAsync();
        var (treasurer2, _) = await factory.CreateTreasurerClientAsync();
        await Add(treasurer1, "Only-in-1", 1);

        var list = (await Data(await treasurer2.GetAsync("/api/apartments"))).GetProperty("apartments");

        Assert.Equal(0, list.GetArrayLength());
    }

    [Fact]
    public async Task Residents_cannot_list_or_add_apartments()
    {
        var (_, treasurerUser) = await factory.CreateTreasurerClientAsync();
        var resident = factory.CreateClientWithToken(
            "Resident", Guid.Parse(treasurerUser.GetProperty("buildingId").GetString()!), Guid.NewGuid());

        var list = await resident.GetAsync("/api/apartments");
        var add = await Add(resident, "Z", 1);

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, add.StatusCode);
        Assert.Equal("FORBIDDEN", await ErrorCode(add));
    }

    [Fact]
    public async Task Anonymous_requests_get_401()
    {
        var response = await factory.CreateClient().GetAsync("/api/apartments");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
