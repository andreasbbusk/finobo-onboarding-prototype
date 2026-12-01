using FinoboPlatform.Core.Errors;
using Sentry.Extensibility;

namespace FinoboPlatform.Api.Telemetry.Sentry;

/// <summary>
/// The 4xx-versus-5xx split, less a provider's outage: decides which exceptions the Sentry middleware
/// turns into an Issue. Both branches are logged either way. See <c>docs/api/shared/telemetry/sentry/issues.md</c>.
/// </summary>
internal sealed class ExpectedClientErrorFilter : IExceptionFilter
{
    /// <summary>Whether this exception is the caller's fault, a provider's outage, or a 503 whose cause is already an Issue.</summary>
    /// <returns><see langword="true"/> to <em>suppress</em> the capture.</returns>
    public bool Filter(Exception ex) => ex switch
    {
        // A 503 is thrown only after its cause was reported, so a second Issue would duplicate it.
        ServiceUnavailableException => true,

        // Nothing for us to fix, and the log line still records it.
        BadGatewayException { IsProviderOutage: true } => true,

        AppException app => app.Status < 500,

        BadHttpRequestException bad => bad.StatusCode is >= 400 and < 500,

        _ => false,
    };
}
