using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Binaye.Api.Domain;
using Binaye.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Tests;

/// <summary>Story 1.3 (API-01): register a treasurer together with their building.</summary>
public class RegisterTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    private static object ValidBody(string email, string password = "Secret123") => new
    {
        fullName = "Test Treasurer",
        email,
        password,
        buildingName = "Test Building",
        city = "Zahle"
    };

    private static string UniqueEmail() => $"t-{Guid.NewGuid():N}@example.test";

    private int CountBuildings()
    {
        using var db = factory.Database.CreateContext(buildingId: null);
        return db.Buildings.Count(); // Buildings have no building filter
    }

    [Fact]
    public async Task Register_creates_treasurer_and_building()
    {
        var email = UniqueEmail();

        var response = await _client.PostAsJsonAsync("/api/auth/register", ValidBody(email));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var data = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal("Treasurer", data.GetProperty("role").GetString());

        using var db = factory.Database.CreateContext(buildingId: null);
        var user = await db.Users.SingleAsync(u => u.Email == email);
        Assert.Equal(UserRole.Treasurer, user.Role);
        Assert.Null(user.ApartmentId);
        Assert.NotEqual("Secret123", user.PasswordHash); // stored hashed, never plain text
        var building = await db.Buildings.SingleAsync(b => b.Id == user.BuildingId);
        Assert.Equal("Test Building", building.Name);
    }

    [Fact]
    public async Task Duplicate_email_is_rejected_and_no_building_is_left_behind()
    {
        var email = UniqueEmail();
        await _client.PostAsJsonAsync("/api/auth/register", ValidBody(email));
        var buildingsBefore = CountBuildings();

        var response = await _client.PostAsJsonAsync("/api/auth/register", ValidBody(email.ToUpperInvariant()));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("EMAIL_TAKEN", json.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(buildingsBefore, CountBuildings()); // the transaction rolled the building back
    }

    [Theory]
    [InlineData("abcdefgh")] // no digit
    [InlineData("12345678")] // no letter
    [InlineData("abc123")]   // too short
    public async Task Weak_password_is_rejected_and_nothing_is_saved(string password)
    {
        var buildingsBefore = CountBuildings();

        var response = await _client.PostAsJsonAsync("/api/auth/register", ValidBody(UniqueEmail(), password));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("VALIDATION_ERROR", json.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(buildingsBefore, CountBuildings());
    }

    [Fact]
    public async Task Missing_fields_return_field_errors()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/register", new { email = "not-an-email" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error");
        Assert.Equal("VALIDATION_ERROR", error.GetProperty("code").GetString());
        var fields = error.GetProperty("details").EnumerateObject().Select(p => p.Name.ToLowerInvariant()).ToList();
        Assert.Contains("email", fields);
        Assert.Contains("password", fields);
        Assert.Contains("buildingname", fields);
    }
}
