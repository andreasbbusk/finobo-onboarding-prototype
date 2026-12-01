using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Http.RequestBodyLimit;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Api.OpenApi;
using FinoboPlatform.Api.Telemetry.Logging;

namespace FinoboPlatform.Api;

/// <summary>
/// The middleware every request passes through, in the one order it may, shared with the test
/// hosts because the order is load-bearing. See <c>docs/api/shared/README.md</c>.
/// </summary>
internal static class PlatformPipeline
{
    /// <summary>Mounts the pipeline. Call it before mapping any endpoint.</summary>
    internal static void UsePlatformPipeline(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // First, because the rate limiter and the client-IP resolver read the connection IP.
        app.UsePlatformTrustedProxy();
        app.UsePlatformRequestLogging();

        // Inside the request log, so the completion line has the status sent; outside the limiter, so a
        // failure there still gets the envelope.
        app.UsePlatformErrorHandling();

        // Directly inside the handler, which answers the refusal this rethrows.
        app.UsePlatformRequestBodyLimit();
        app.UsePlatformRateLimiting();

        // After the limiter, so a limited route refuses a flood before any credential check; before the
        // endpoint delegate, where binding and validation run, so 401 precedes 400.
        app.UsePlatformAuthorization();

        // After authorization, the first point a signed-in account or a phone proof is known to key on.
        app.UsePlatformAccountRateLimiting();

        // Inside the error handler, so a response that breaks its schema still gets the envelope.
        app.UsePlatformResponseContract();
    }
}
