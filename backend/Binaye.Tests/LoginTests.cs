using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Binaye.Tests.Infrastructure;
using Microsoft.IdentityModel.Tokens;

namespace Binaye.Tests;

/// <summary>Story 1.4 (API-02): login, JWT contents, lockout, and protected endpoints.</summary>
public class LoginTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private const string Password = "Secret123";

    private async Task<string> RegisterAsync()
    {
        var email = $"t-{Guid.NewGuid():N}@example.test";
        (await _client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "Test Treasurer",
            email,
            password = Password,
            buildingName = "Test Building",
            city = "Zahle"
        })).EnsureSuccessStatusCode();
        return email;
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        _client.PostAsJsonAsync("/api/auth/login", new { email, password });

    private static async Task<string> ErrorCode(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetProperty("code").GetString()!;

    [Fact]
    public async Task Login_returns_a_token_with_the_TDD_claims_valid_for_2_hours()
    {
        var email = await RegisterAsync();

        var response = await LoginAsync(email, Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(data.GetProperty("token").GetString());

        Assert.Equal("HS256", jwt.Header.Alg);
        Assert.Equal(data.GetProperty("user").GetProperty("id").GetString(), jwt.Subject);
        Assert.Equal("Treasurer", jwt.Claims.Single(c => c.Type == "role").Value);
        Assert.Equal(data.GetProperty("user").GetProperty("buildingId").GetString(),
            jwt.Claims.Single(c => c.Type == "buildingId").Value);
        Assert.DoesNotContain(jwt.Claims, c => c.Type == "apartmentId"); // treasurer has no apartment
        Assert.InRange(jwt.ValidTo - DateTime.UtcNow, TimeSpan.FromMinutes(119), TimeSpan.FromMinutes(121));
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_give_the_same_error()
    {
        var email = await RegisterAsync();

        var wrongPassword = await LoginAsync(email, "Wrong1234");
        var unknownEmail = await LoginAsync("nobody@example.test", Password);

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal("INVALID_CREDENTIALS", await ErrorCode(wrongPassword));
        Assert.Equal("INVALID_CREDENTIALS", await ErrorCode(unknownEmail));
    }

    [Fact]
    public async Task Five_failed_logins_lock_the_account_even_for_the_right_password()
    {
        var email = await RegisterAsync();

        for (var i = 1; i <= 4; i++)
            Assert.Equal("INVALID_CREDENTIALS", await ErrorCode(await LoginAsync(email, "Wrong1234")));
        var fifth = await LoginAsync(email, "Wrong1234");
        var correctAfterLock = await LoginAsync(email, Password);

        Assert.Equal(HttpStatusCode.Locked, fifth.StatusCode);
        Assert.Equal("ACCOUNT_LOCKED", await ErrorCode(fifth));
        Assert.Equal(HttpStatusCode.Locked, correctAfterLock.StatusCode);
    }

    [Fact]
    public async Task Protected_endpoint_without_token_returns_401_envelope()
    {
        var response = await _client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("UNAUTHENTICATED", await ErrorCode(response));
    }

    [Fact]
    public async Task Protected_endpoint_with_valid_token_returns_the_user()
    {
        var (client, user) = await factory.CreateTreasurerClientAsync();

        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal(user.GetProperty("id").GetString(), data.GetProperty("id").GetString());
        Assert.Equal("Treasurer", data.GetProperty("role").GetString());
    }

    [Fact]
    public async Task Token_signed_with_another_key_is_rejected()
    {
        // A forged token: right claims, but signed with a key the attacker made up.
        var fakeKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("attacker-key-0123456789-abcdefghijklmnopqrstu"));
        var forged = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            issuer: "Binaye.Api", audience: "Binaye.Web",
            claims: [new("sub", Guid.NewGuid().ToString()), new("role", "Treasurer")],
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(fakeKey, SecurityAlgorithms.HmacSha256)));
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", forged);

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
