namespace FinoboPlatform.Core.Errors;

/// <summary>
/// 500, and reported to Sentry. Carries no details: a 5xx says only that we failed, and
/// the cause travels as the inner exception into the logs rather than into the response.
/// </summary>
public sealed class InternalErrorException(
    string message = InternalErrorException.DefaultMessage,
    Exception? innerException = null)
    : AppException(500, ApiErrorCode.InternalError, message, details: null, innerException)
{
    /// <summary>The opaque 500's text.</summary>
    public const string DefaultMessage = "Internal server error";
}
