namespace Binaye.Api.Common;

/// <summary>
/// Global error handler. A "middleware" is a step every HTTP request passes through;
/// this one wraps the rest of the pipeline in a try/catch.
/// - <see cref="ApiException"/> (expected business error) → its own status code and error code.
/// - Any other exception (a bug, database down, ...) → 500 with a generic message.
///   The real details are logged on the server only, never sent to the client (TDD §7.1).
/// </summary>
public class ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (ApiException ex) when (!context.Response.HasStarted)
        {
            if (ex.Code == "FORBIDDEN") LogRefused(logger, context);
            await WriteError(context, ex.StatusCode, ApiResponse.Fail(ex.Code, ex.Message, ex.Details));
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            logger.LogError(ex, "Unhandled exception for user {UserId} on {Method} {Path}",
                UserId(context), context.Request.Method, context.Request.Path);
            await WriteError(context, StatusCodes.Status500InternalServerError,
                ApiResponse.Fail("INTERNAL_ERROR", "Something went wrong, please try again."));
        }
    }

    /// <summary>One log line per refused request (TDD §9.2): who and where, never tokens or request bodies.</summary>
    public static void LogRefused(ILogger logger, HttpContext context) =>
        logger.LogWarning("Refused access for user {UserId} on {Method} {Path}",
            UserId(context), context.Request.Method, context.Request.Path);

    private static string UserId(HttpContext context) => context.User.FindFirst(ClaimNames.UserId)?.Value ?? "anonymous";

    private static Task WriteError(HttpContext context, int statusCode, ApiResponse<object> body)
    {
        context.Response.StatusCode = statusCode;
        return context.Response.WriteAsJsonAsync(body);
    }
}
