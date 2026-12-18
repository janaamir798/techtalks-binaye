using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Binaye.Api.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace Binaye.Tests;

/// <summary>
/// Story 1.1 checks: the API starts and every response uses the standard envelope.
/// WebApplicationFactory runs the real API in memory, so no server needs to be started.
/// </summary>
public class SkeletonTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Health_returns_success_envelope()
    {
        var response = await _client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(json.GetProperty("success").GetBoolean());
        Assert.Equal("ok", json.GetProperty("data").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Unknown_api_route_returns_error_envelope()
    {
        var response = await _client.GetAsync("/api/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(json.GetProperty("success").GetBoolean());
        Assert.Equal("NOT_FOUND", json.GetProperty("error").GetProperty("code").GetString());
    }
}

/// <summary>Unit tests for the global error handler, using a fake HttpContext.</summary>
public class ErrorHandlingMiddlewareTests
{
    private static async Task<(int Status, JsonElement Body)> Run(RequestDelegate throwingNext)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var middleware = new ErrorHandlingMiddleware(throwingNext, NullLogger<ErrorHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        context.Response.Body.Position = 0;
        var body = await JsonSerializer.DeserializeAsync<JsonElement>(context.Response.Body);
        return (context.Response.StatusCode, body);
    }

    [Fact]
    public async Task ApiException_becomes_its_status_code_and_error_code()
    {
        var (status, body) = await Run(_ =>
            throw new ApiException(409, "PERIOD_CLOSED", "Dues for this month have already been generated."));

        Assert.Equal(409, status);
        Assert.False(body.GetProperty("success").GetBoolean());
        Assert.Equal("PERIOD_CLOSED", body.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("Dues for this month have already been generated.",
            body.GetProperty("error").GetProperty("message").GetString());
    }

    [Fact]
    public async Task Unexpected_exception_becomes_500_without_leaking_details()
    {
        var (status, body) = await Run(_ => throw new InvalidOperationException("secret connection string"));

        Assert.Equal(500, status);
        Assert.Equal("INTERNAL_ERROR", body.GetProperty("error").GetProperty("code").GetString());
        Assert.DoesNotContain("secret", body.GetRawText());
    }
}
