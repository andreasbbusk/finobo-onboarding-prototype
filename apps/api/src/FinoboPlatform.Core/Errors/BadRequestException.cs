namespace FinoboPlatform.Core.Errors;

/// <summary>400.</summary>
public sealed class BadRequestException(string message, object? details = null)
    : AppException(400, ApiErrorCode.BadRequest, message, details)
{
    /// <summary>The message a request that fails its contract schema is rejected with.</summary>
    public const string RequestValidationFailed = "Request validation failed";

    /// <summary>
    /// A request-schema validation failure. Maps to <c>bad_request</c> and not to
    /// <c>validation_error</c> — see <see cref="SchemaValidationException"/>.
    /// </summary>
    public static BadRequestException FromRequestValidation(object details) =>
        new(RequestValidationFailed, details);
}
