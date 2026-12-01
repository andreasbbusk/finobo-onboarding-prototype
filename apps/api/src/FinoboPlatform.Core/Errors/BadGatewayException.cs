namespace FinoboPlatform.Core.Errors;

/// <summary>
/// 502. An upstream provider failed, timed out, or answered unreadably. A 5xx deliberately, so it
/// reaches Sentry rather than being retried out of, unless <see cref="IsProviderOutage"/> is set.
/// </summary>
public sealed class BadGatewayException(
    string message = BadGatewayException.DefaultMessage,
    Exception? innerException = null)
    : AppException(502, ApiErrorCode.BadGateway, message, details: null, innerException)
{
    /// <summary>The 502's text.</summary>
    public const string DefaultMessage = "Upstream service failed";

    /// <summary>Whether the provider timed out, could not be reached or answered 5xx: no Issue, since there is nothing for us to fix.</summary>
    public bool IsProviderOutage { get; init; }
}
