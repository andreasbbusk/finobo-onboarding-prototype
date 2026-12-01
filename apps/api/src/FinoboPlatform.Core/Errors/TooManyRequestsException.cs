namespace FinoboPlatform.Core.Errors;

/// <summary>
/// 429 for a handler that hit an upstream quota of its own. The rate limiter does not
/// throw this — see <c>docs/api/shared/errors.md</c>.
/// </summary>
public sealed class TooManyRequestsException(string message = TooManyRequestsException.DefaultMessage)
    : AppException(429, ApiErrorCode.TooManyRequests, message)
{
    /// <summary>The 429's text.</summary>
    public const string DefaultMessage = "Too many requests";
}
