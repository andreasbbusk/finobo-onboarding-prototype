namespace FinoboPlatform.Core.Errors;

/// <summary>
/// 400 with <c>validation_error</c>: a schema parse that failed outside request validation, which
/// maps to <c>bad_request</c> instead (<see cref="BadRequestException.FromRequestValidation"/>).
/// </summary>
public sealed class SchemaValidationException(
    object details,
    string message = BadRequestException.RequestValidationFailed)
    : AppException(400, ApiErrorCode.ValidationError, message, details);
