using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Binaye.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace Binaye.Tests;

/// <summary>Story 1.7 (TDD §9.2): failed logins and refused access are logged, without private data.</summary>
public class SecurityLogTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    /// <summary>Keeps every log line in memory, so a test can read what was logged.</summary>
    private sealed class LogCapture : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lines { get; } = new();
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> format) =>
            Lines.Enqueue(format(state, ex));
        public void Dispose() { }
    }

    [Fact]
    public async Task Refused_access_and_failed_logins_are_logged_with_user_and_path_but_no_secrets()
    {
        var log = new LogCapture();
        using var api = factory.WithWebHostBuilder(builder => builder.ConfigureLogging(logging => logging.AddProvider(log)));
        var (treasurer, user) = await factory.CreateTreasurerClientAsync();
        var apartment = await treasurer.AddApartment("A");
        var other = await treasurer.AddApartment("B");
        var token = factory.CreateClientWithToken("Resident", user.GetProperty("buildingId").GetGuid(), apartment)
            .DefaultRequestHeaders.Authorization!;
        var residentId = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(token.Parameter).Subject;
        var resident = api.CreateClient();
        resident.DefaultRequestHeaders.Authorization = token;
        var email = user.GetProperty("email").GetString()!;
        var anonymous = api.CreateClient();

        await (await resident.GetAsync("/api/periods")).AssertError(HttpStatusCode.Forbidden, "FORBIDDEN");             // wrong role
        await (await resident.GetAsync($"/api/apartments/{other}/statement")).AssertError(HttpStatusCode.Forbidden, "FORBIDDEN"); // wrong apartment
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/expenses")).StatusCode);
        await anonymous.PostAsJsonAsync("/api/auth/login", new { email, password = "WrongSecret1" });
        await anonymous.PostAsJsonAsync("/api/auth/login", new { email = "nobody@example.test", password = "WrongSecret1" });

        Assert.Contains($"Refused access for user {residentId} on GET /api/periods", log.Lines);
        Assert.Contains($"Refused access for user {residentId} on GET /api/apartments/{other}/statement", log.Lines);
        Assert.Contains("Refused access for user anonymous on GET /api/expenses", log.Lines);
        Assert.Contains($"Failed login for user {user.GetProperty("id").GetGuid()} on /api/auth/login: wrong password", log.Lines);
        Assert.Contains("Failed login for an unknown email on /api/auth/login", log.Lines);
        Assert.DoesNotContain(log.Lines, line => line.Contains("WrongSecret1") || line.Contains("nobody@example.test") || line.Contains(token.Parameter!));
    }
}
