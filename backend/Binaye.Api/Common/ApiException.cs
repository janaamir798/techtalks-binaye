namespace Binaye.Api.Common;

/// <summary>
/// An expected business error (for example "dues already generated").
/// Services throw it; <see cref="ErrorHandlingMiddleware"/> turns it into an HTTP response
/// with the right status code and the standard error shape. This keeps controllers free of
/// try/catch blocks and keeps every error response consistent.
/// </summary>
/// <example>throw new ApiException(409, "PERIOD_CLOSED", "Dues for this month have already been generated.");</example>
public class ApiException : Exception
{
    public int StatusCode { get; }
    public string Code { get; }
    public object? Details { get; }

    public ApiException(int statusCode, string code, string message, object? details = null)
        : base(message)
    {
        StatusCode = statusCode;
        Code = code;
        Details = details;
    }

    /// <summary>400 in the same shape as the automatic validation errors, so a form can show it under the field.</summary>
    public static ApiException Validation(string field, string message) =>
        new(StatusCodes.Status400BadRequest, "VALIDATION_ERROR", "Some fields are invalid.",
            new Dictionary<string, string[]> { [field] = [message] });

    public static ApiException NotFound(string message) =>
        new(StatusCodes.Status404NotFound, "NOT_FOUND", message);
}
