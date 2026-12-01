using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using OpenTelemetry.Trace;
using Sentry.AspNetCore;

namespace FinoboPlatform.EntraMailRouter.Telemetry;

/// <summary>Reports to the API's Sentry project with the API's settings, tagged as this service, and traces and logs its requests.</summary>
internal static class EntraMailRouterSentryStartup
{
    /// <summary>The tag that tells the router's events from the API's.</summary>
    internal const string ServiceTag = "service";

    /// <summary>The router's value for <see cref="ServiceTag"/>, and its spans' <c>service.name</c>.</summary>
    internal const string ServiceName = "entra-mail-router";

    /// <summary>Configures the Sentry SDK, the request traces and the log export for this host.</summary>
    internal static void AddEntraMailRouterSentry(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.WebHost.UseSentry((context, options) => Configure(options, context.HostingEnvironment));

        // Entra is the only caller, so no request continues a trace.
        builder.Services.AddPlatformTracing<SentryAspNetCoreOptions>(ServiceName, _ => new CompositeTextMapPropagator([]))
            .AddPlatformLogExport<SentryAspNetCoreOptions>()
            .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation(options =>
                options.Filter = context => !IsHealthProbe(context.Request.Path.Value)));
    }

    private static void Configure(SentryAspNetCoreOptions options, IWebHostEnvironment environment)
    {
        PlatformSentryOptions.Configure(options, environment);
        options.DefaultTags[ServiceTag] = ServiceName;

        // The SDK stops tracing, and an error event takes the trace of the span that is current.
        options.UseOtlp();
    }

    // The container probes call /health every few seconds and would be most of the traces.
    private static bool IsHealthProbe(string? path) =>
        string.Equals(path, EntraMailRouterStartup.HealthRoute, StringComparison.OrdinalIgnoreCase);
}
