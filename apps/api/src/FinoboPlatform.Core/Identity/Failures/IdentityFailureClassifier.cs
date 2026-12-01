using FinoboPlatform.Core.Errors;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Core.Identity.Failures;

/// <summary>Classifies an identity-provider failure and escalates outages and rate limits.</summary>
// Run before a call site's own 4xx, so an unreachable tenant cannot hide behind a 401.
public static partial class IdentityFailureClassifier
{
    private const string RateLimitMessage = "Too many attempts — please wait and try again";

    /// <summary>Returns for a client error and throws otherwise.</summary>
    /// <exception cref="BadGatewayException">The provider answered 5xx or did not answer.</exception>
    /// <exception cref="TooManyRequestsException">The provider answered 429.</exception>
    public static void ThrowUnlessClientError(
        ILogger logger,
        IdentityFailure failure,
        IdentityOperation operation)
    {
        if (IsClientError(failure))
        {
            return;
        }

        if (Classify(failure) is IdentityFailureKind.RateLimit)
        {
            LogRateLimit(logger, operation.WireValue(), failure.Status, failure.Code);
            throw new TooManyRequestsException(RateLimitMessage);
        }

        LogOutage(logger, operation.WireValue(), failure.Status, failure.Code);
        throw new BadGatewayException(
            $"Auth provider failed: {operation.WireValue()}",
            new IdentityFailureException(failure, operation));
    }

    /// <summary>Whether the provider refused the caller rather than failing to serve them.</summary>
    public static bool IsClientError(IdentityFailure failure) =>
        Classify(failure) is IdentityFailureKind.ClientError;

    // `0` alongside null is not redundant: both mean no response was received, and
    // dropping either reclassifies an outage as a client error.
    private static IdentityFailureKind Classify(IdentityFailure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);

        return failure.Status switch
        {
            null or 0 or >= 500 => IdentityFailureKind.Outage,
            429 => IdentityFailureKind.RateLimit,
            _ => IdentityFailureKind.ClientError,
        };
    }

    // Logged here because no email address is in scope. Not `Code`: the Sentry scrubber drops that key.
    [LoggerMessage(
        EventId = 40,
        Level = LogLevel.Error,
        Message = "Identity provider request failed {Operation} {ProviderStatus} {ProviderErrorCode}")]
    private static partial void LogOutage(
        ILogger logger,
        string operation,
        int? providerStatus,
        string? providerErrorCode);

    [LoggerMessage(
        EventId = 41,
        Level = LogLevel.Warning,
        Message = "Identity provider rate limit hit {Operation} {ProviderStatus} {ProviderErrorCode}")]
    private static partial void LogRateLimit(
        ILogger logger,
        string operation,
        int? providerStatus,
        string? providerErrorCode);

    private enum IdentityFailureKind
    {
        Outage,
        RateLimit,
        ClientError,
    }
}
