using System.Net;
using System.Net.Http.Json;
using Binaye.Tests.Infrastructure;

namespace Binaye.Tests;

/// <summary>Story 1.6: at most 10 requests per minute to /api/auth/* from one address.</summary>
public class RateLimitTests
{
    [Fact]
    public async Task The_11th_auth_request_in_a_minute_gets_429_but_other_pages_still_work()
    {
        using var factory = new ApiFactory { AuthRequestsPerMinute = 10 };
        var client = factory.CreateClient();
        Task<HttpResponseMessage> Login() =>
            client.PostAsJsonAsync("/api/auth/login", new { email = $"{Guid.NewGuid():N}@example.test", password = "Wrong1234" });

        for (int i = 1; i <= 10; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await Login()).StatusCode);

        await (await Login()).AssertError(HttpStatusCode.TooManyRequests, "TOO_MANY_REQUESTS",
            "Too many attempts. Please wait a minute and try again.");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/health")).StatusCode);
    }
}
