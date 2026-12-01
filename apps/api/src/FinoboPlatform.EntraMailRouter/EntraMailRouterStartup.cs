using FinoboPlatform.EntraMailRouter.Authentication;
using FinoboPlatform.EntraMailRouter.OtpSend;
using FinoboPlatform.EntraMailRouter.Telemetry;

namespace FinoboPlatform.EntraMailRouter;

/// <summary>The router's whole composition, shared with the tests that stand it up.</summary>
internal static class EntraMailRouterStartup
{
    /// <summary>The route the container probes call.</summary>
    internal const string HealthRoute = "/health";

    /// <summary>Registers logging, Sentry, the callout's authentication and the code's send.</summary>
    /// <exception cref="Microsoft.Extensions.Options.OptionsValidationException">Resend is not configured.</exception>
    internal static void AddEntraMailRouter(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Logging first: it clears the providers, and Sentry's has to survive that.
        builder.AddEntraMailRouterLogging();
        builder.AddEntraMailRouterSentry();
        builder.AddAuthenticationEvents();
        builder.AddOtpSend();
    }

    /// <summary>Mounts authentication and maps the two routes.</summary>
    internal static void UseEntraMailRouter(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseAuthentication();
        app.UseAuthorization();

        // Unguarded: the container probes carry no token.
        app.MapGet(HealthRoute, () => TypedResults.Ok(new HealthResponse("ok")));
        app.MapOtpSend();
    }
}
