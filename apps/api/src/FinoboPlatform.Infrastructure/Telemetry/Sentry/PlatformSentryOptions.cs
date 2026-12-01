using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sentry.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>The Sentry settings every host shares; each host adds what needs ASP.NET Core. See <c>docs/api/shared/telemetry/sentry/setup.md</c>.</summary>
public static class PlatformSentryOptions
{
    /// <summary>The variable the SDK reads a release from when the configuration names none.</summary>
    internal const string ReleaseVariable = "SENTRY_RELEASE";

    /// <summary>The log-scope tags dropped from every event.</summary>
    internal static IReadOnlyList<string> DroppedTags { get; } = ["Uri", "OriginalFormat", "ConnectionId"];

    /// <summary>Applies the shared settings to a host's Sentry options.</summary>
    public static void Configure(SentryLoggingOptions options, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);

        // The SDK's stand-down DSN when none is supplied (SENTRY_DSN still wins). A missing DSN throws
        // out of host construction, which fails `dotnet build` because the build boots the host.
        options.Dsn ??= SentryConstants.DisableSdkDsnValue;

        ConfigurePiiScrubbing(options);

        // Log lines become breadcrumbs only. By default every LogError is an Issue, and an unhandled
        // exception arrives twice.
        options.MinimumEventLevel = LogLevel.None;

        // Off: SentryLog cannot enumerate an event's attributes, so the redaction walk would miss them.
        // Log lines go through OpenTelemetry and SentryLogExporter instead.
        options.EnableLogs = false;

        // Sentry's HTTP handler would otherwise put the trace's sentry-trace and baggage on every outgoing call.
        options.TracePropagationTargets = [];

        options.Environment ??= environment.EnvironmentName.ToLowerInvariant();
        options.TracesSampleRate ??= 1.0;

        // Resolved here instead of on the first event, so spans can carry it too.
        options.Release = ResolveRelease(options.Release);
        ConfigureNoiseFilters(options);
    }

    private static void ConfigurePiiScrubbing(SentryOptions options)
    {
        // Not configurable, deliberately: this is Danish consumer-credit data, and
        // default PII capture would put request bodies and identities on the wire.
        options.SendDefaultPii = false;

        // Loaded during configuration so a bad rules file stops the host; the scrubber would
        // otherwise drop every event.
        PiiRedaction.EnsureRulesLoaded();
        options.SetBeforeSend(SentryPiiScrubber.ScrubEvent);
    }

    // Not the SDK's Name@1.0.0+<sha>: once a few of a project's newest releases are semver, Sentry ranks
    // them by version, and a deployed image tag is none, so it never counts as the latest release.
    private static string? ResolveRelease(string? configured) =>
        NullIfWhiteSpace(configured)
        ?? NullIfWhiteSpace(Environment.GetEnvironmentVariable(ReleaseVariable))
        ?? NullIfWhiteSpace(Assembly.GetEntryAssembly()?.GetName().Name);

    private static string? NullIfWhiteSpace(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    private static void ConfigureNoiseFilters(SentryOptions options)
    {
        options.SetBeforeBreadcrumb(FrameworkBreadcrumbFilter.Filter);
        options.ReportAssembliesMode = ReportAssembliesMode.None;
        options.AddEventProcessor(new RuntimeContextFilter());

        // Anchored, because a plain string is a substring match and "Uri" would also drop "SecurityLevel".
        foreach (var tag in DroppedTags)
        {
            options.TagFilters.Add(new Regex($"^{Regex.Escape(tag)}$", RegexOptions.CultureInvariant));
        }
    }
}
