using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Binaye.Api.Domain;
using Binaye.Api.Services;
using Binaye.Tests.Infrastructure;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Tests;

/// <summary>Story 2.4 (API-03, TDD T-01 part): a resident accepts an invitation link.</summary>
public class AcceptInvitationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _anonymous = factory.CreateClient();

    private static async Task<JsonElement> Data(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");

    private static async Task<JsonElement> Error(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error");

    /// <summary>Treasurer adds apartment "A" and creates an invitation; returns (apartmentId, token).</summary>
    private async Task<(Guid ApartmentId, string Token)> InviteAsync()
    {
        var (treasurer, _) = await factory.CreateTreasurerClientAsync();
        var apartment = await Data(await treasurer.PostAsJsonAsync("/api/apartments",
            new { number = "A", shareUnits = 1, occupantType = "Owner" }));
        var apartmentId = apartment.GetProperty("id").GetGuid();
        var invitation = await Data(await treasurer.PostAsync($"/api/apartments/{apartmentId}/invitations", null));
        var link = new Uri(invitation.GetProperty("link").GetString()!);
        return (apartmentId, QueryHelpers.ParseQuery(link.Query)["token"].ToString());
    }

    private Task<HttpResponseMessage> AcceptAsync(string token, string? email = null, string password = "Resident1") =>
        _anonymous.PostAsJsonAsync("/api/auth/accept-invitation", new
        {
            token,
            fullName = "Resident A",
            email = email ?? $"r-{Guid.NewGuid():N}@example.test",
            password
        });

    private DateTime? UsedAt(string token)
    {
        using var db = factory.Database.CreateContext(buildingId: null);
        var hash = InvitationService.HashToken(token);
        return db.Invitations.IgnoreQueryFilters().Single(i => i.TokenHash == hash).UsedAt;
    }

    [Fact]
    public async Task Valid_link_creates_a_resident_of_that_apartment_and_logs_them_in()
    {
        var (apartmentId, token) = await InviteAsync();
        var email = $"r-{Guid.NewGuid():N}@example.test";

        var response = await AcceptAsync(token, email);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var data = await Data(response);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(data.GetProperty("token").GetString());
        Assert.Equal("Resident", jwt.Claims.Single(c => c.Type == "role").Value);
        Assert.Equal(apartmentId.ToString(), jwt.Claims.Single(c => c.Type == "apartmentId").Value);

        using var db = factory.Database.CreateContext(buildingId: null);
        var user = await db.Users.SingleAsync(u => u.Email == email);
        Assert.Equal(UserRole.Resident, user.Role);
        Assert.Equal(apartmentId, user.ApartmentId);
        Assert.NotNull(UsedAt(token)); // the invitation is now used
    }

    [Fact]
    public async Task A_used_link_is_refused_with_the_PRD_message()
    {
        var (_, token) = await InviteAsync();
        await AcceptAsync(token);

        var second = await AcceptAsync(token);

        Assert.Equal(HttpStatusCode.Gone, second.StatusCode);
        var error = await Error(second);
        Assert.Equal("INVITATION_INVALID", error.GetProperty("code").GetString());
        Assert.Equal("This invitation is no longer valid", error.GetProperty("message").GetString());
    }

    [Fact]
    public async Task A_link_older_than_7_days_is_refused_and_creates_no_account()
    {
        var (_, token) = await InviteAsync();
        using (var db = factory.Database.CreateContext(buildingId: null))
        {
            // Pretend the invitation was created 8 days ago.
            var hash = InvitationService.HashToken(token);
            await db.Invitations.IgnoreQueryFilters().Where(i => i.TokenHash == hash)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, DateTime.UtcNow.AddDays(-1)));
        }
        var email = $"r-{Guid.NewGuid():N}@example.test";

        var response = await AcceptAsync(token, email);

        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
        using var check = factory.Database.CreateContext(buildingId: null);
        Assert.False(await check.Users.AnyAsync(u => u.Email == email));
    }

    [Fact]
    public async Task A_made_up_token_is_refused()
    {
        var response = await AcceptAsync("this-is-not-a-real-token");

        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
    }

    [Fact]
    public async Task Email_taken_leaves_the_link_unused_so_it_can_be_retried()
    {
        var (_, token) = await InviteAsync();
        var (_, otherToken) = await InviteAsync();
        var email = $"r-{Guid.NewGuid():N}@example.test";
        await AcceptAsync(otherToken, email); // someone already uses this email

        var conflict = await AcceptAsync(token, email);
        var retry = await AcceptAsync(token); // same link, different email

        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode); // the transaction rolled "used" back
    }

    [Fact]
    public async Task Weak_password_leaves_the_link_unused()
    {
        var (_, token) = await InviteAsync();

        var response = await AcceptAsync(token, password: "abcdefgh");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(UsedAt(token));
    }

    [Fact]
    public async Task The_new_resident_can_log_in_but_cannot_use_treasurer_endpoints()
    {
        var (_, token) = await InviteAsync();
        var email = $"r-{Guid.NewGuid():N}@example.test";
        await AcceptAsync(token, email, "Resident1");

        var login = await Data(await _anonymous.PostAsJsonAsync("/api/auth/login", new { email, password = "Resident1" }));
        var resident = factory.CreateClient();
        resident.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", login.GetProperty("token").GetString());

        Assert.Equal("Resident", login.GetProperty("user").GetProperty("role").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await resident.GetAsync("/api/apartments")).StatusCode);
    }

    [Fact]
    public async Task Opening_a_link_says_whether_it_is_still_valid_without_using_it()
    {
        var (_, token) = await InviteAsync();
        Task<HttpResponseMessage> Check(string t) => _anonymous.PostAsJsonAsync("/api/auth/check-invitation", new { token = t });

        Assert.True((await (await Check(token)).Data()).GetProperty("valid").GetBoolean());
        Assert.Null(UsedAt(token)); // looking at the link does not use it up

        await AcceptAsync(token);
        foreach (var bad in new[] { token, "this-is-not-a-real-token" })
            await (await Check(bad)).AssertError(HttpStatusCode.Gone, "INVITATION_INVALID", "This invitation is no longer valid");
    }

    [Fact]
    public async Task Deactivating_an_apartment_stops_its_residents_from_logging_in_until_it_is_active_again()
    {
        var (treasurer, _) = await factory.CreateTreasurerClientAsync();
        var apartment = await treasurer.AddApartment("A");
        var emails = new[] { $"r-{Guid.NewGuid():N}@example.test", $"r-{Guid.NewGuid():N}@example.test" };
        foreach (var email in emails)
        {
            var link = new Uri((await (await treasurer.PostAsync($"/api/apartments/{apartment}/invitations", null)).Data()).GetProperty("link").GetString()!);
            await (await AcceptAsync(QueryHelpers.ParseQuery(link.Query)["token"].ToString(), email)).Data();
        }
        Task<HttpResponseMessage> SetActive(bool isActive) =>
            treasurer.PutAsJsonAsync($"/api/apartments/{apartment}", new { shareUnits = 1, occupantType = "Owner", isActive });
        Task<HttpResponseMessage> Login(string email, string password) =>
            _anonymous.PostAsJsonAsync("/api/auth/login", new { email, password });

        await (await SetActive(false)).Data();
        foreach (var email in emails)
            await (await Login(email, "Resident1")).AssertError(HttpStatusCode.Forbidden, "APARTMENT_INACTIVE");
        // Without the right password, nothing about the apartment is revealed.
        await (await Login(emails[0], "Wrong1234")).AssertError(HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");

        await (await SetActive(true)).Data();
        await (await Login(emails[0], "Resident1")).Data();
    }
}
