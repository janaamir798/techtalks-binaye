using System.Text.Json.Serialization;

namespace Binaye.Api.Common;

/// <summary>
/// The single response shape used by every endpoint (TDD §5.2 "Response Shapes").
/// Success:  { "success": true,  "data":  { ... } }
/// Failure:  { "success": false, "error": { "code": "...", "message": "..." } }
/// Using one shape everywhere lets the React app handle all responses in one place.
/// </summary>
public record ApiResponse<T>(
    bool Success,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] T? Data,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ApiError? Error)
{
    public static ApiResponse<T> Ok(T data) => new(true, data, null);
}

/// <summary>Error details. <c>Code</c> is a stable machine-readable value (e.g. PERIOD_CLOSED);
/// <c>Message</c> is shown to the user; <c>Details</c> carries extra data such as field errors.</summary>
public record ApiError(
    string Code,
    string Message,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? Details = null);

/// <summary>Helper for building failure responses: <c>ApiResponse.Fail("NOT_FOUND", "...")</c>.</summary>
public static class ApiResponse
{
    public static ApiResponse<object> Fail(string code, string message, object? details = null) =>
        new(false, null, new ApiError(code, message, details));
}
