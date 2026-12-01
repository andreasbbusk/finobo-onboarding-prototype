using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.ContractTests.Telemetry;

/// <summary>
/// Log lines as the pipeline exports them to Sentry's OTLP endpoint: the message rendered from scrubbed values, the
/// exception as scrubbed text, no scope, and a line that cannot be scrubbed dropped.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed partial class SentryLogExportTests
{
    private const string Email = "jane.doe@example.dk";

    private const string Topic = $"a call to {Email}";

    private const string TypedQuery = "Ærøvej 4, 2. th, 5000 Odense C";

    private const string Slug = "aeroevej-4-5000-odense-c";

    [Fact]
    public async Task Exports_a_requests_lines_scrubbed_and_on_the_requests_span()
    {
        using var receiver = OtlpReceiver.Start();

        // The client has its response before the server ends the span, and so before the last line is certain.
        await ExportAsync(receiver, async host =>
        {
            await host.GetProbeAsync($"{PlatformTestHost.ThrowingProbe}?email={Email}");
            await host.Services.GetRequiredService<EndedSpans>().WaitAsync(1);
        });

        // Arrival, error and completion: the request's own lines, each naming its RequestId.
        var span = Assert.Single(receiver.Spans);
        var lines = receiver.Logs.Where(line => line.Attributes.ContainsKey("RequestId")).ToList();
        Assert.Equal(3, lines.Count);
        Assert.All(lines, line => Assert.Equal((span.TraceId, span.SpanId), (line.TraceId, line.SpanId)));
        var arrival = Assert.Single(lines, line => line.Body?.StartsWith("incoming request", StringComparison.Ordinal) == true);
        Assert.Equal($"{PlatformTestHost.ThrowingProbe}?email=[Filtered]", arrival.Attributes["Url"]);
        Assert.Equal($"incoming request {arrival.Attributes["RequestId"]} GET {arrival.Attributes["Url"]} localhost", arrival.Body);
        var error = Assert.Single(lines, line => line.Attributes.ContainsKey("exception.message"));
        Assert.Equal("signIn exploded for [Filtered]", error.Attributes["exception.message"]);
        Assert.DoesNotContain("jane.doe", receiver.ShippedLogs, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Renders_the_message_from_the_scrubbed_values()
    {
        using var receiver = OtlpReceiver.Start();

        await ExportAsync(receiver, logger => LogMail(logger, Email, Topic, 12.345));

        var line = Assert.Single(receiver.Logs, line => line.Attributes.ContainsKey("Topic"));
        Assert.Equal("Mail to [Filtered] about a call to [Filtered] in {braces} took    12.3 ms", line.Body);
        Assert.Equal(("[Filtered]", "a call to [Filtered]", 12.345), (line.Attributes["Email"], line.Attributes["Topic"], line.Attributes["ElapsedMs"]));
        Assert.DoesNotContain("jane.doe", receiver.ShippedLogs, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Scrubs_a_message_built_by_interpolation()
    {
        using var receiver = OtlpReceiver.Start();
        var email = Email;

        // A library outside this solution can log one, and its template then carries the value as text.
#pragma warning disable CA1848, CA1873, CA2254
        await ExportAsync(receiver, logger => logger.LogInformation($"Interpolated {email}"));
#pragma warning restore CA1848, CA1873, CA2254

        Assert.Contains(receiver.Logs, line => line.Body == "Interpolated [Filtered]");
        Assert.DoesNotContain("jane.doe", receiver.ShippedLogs, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Writes_the_exception_as_scrubbed_type_message_and_stack_trace()
    {
        using var receiver = OtlpReceiver.Start();

        var exception = Assert.Throws<InvalidOperationException>(void () => throw new InvalidOperationException($"no contact for {Email}"));

        await ExportAsync(receiver, logger => LogLookupFailed(logger, exception));

        var line = Assert.Single(receiver.Logs, line => line.Body == "Lookup failed");
        Assert.Equal("System.InvalidOperationException", line.Attributes["exception.type"]);
        Assert.Equal("no contact for [Filtered]", line.Attributes["exception.message"]);
        Assert.StartsWith(
            $"System.InvalidOperationException: no contact for [Filtered]{Environment.NewLine}   at ",
            (string)line.Attributes["exception.stacktrace"],
            StringComparison.Ordinal);
        Assert.DoesNotContain("jane.doe", receiver.ShippedLogs, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Drops_a_line_it_cannot_scrub_and_exports_the_rest()
    {
        using var receiver = OtlpReceiver.Start();

        // Straight to the OpenTelemetry provider, so the scrub is the only reader of the value.
        await ExportAsync(receiver, host =>
        {
            var logger = host.Services.GetServices<ILoggerProvider>().OfType<OpenTelemetryLoggerProvider>().Single().CreateLogger("probe");
            ProbeValue unreadable = new(null), readable = new("kept");
            LogValue(logger, unreadable);
            LogValue(logger, readable);
            return Task.CompletedTask;
        });

        Assert.Equal(["Value kept"], receiver.Logs.Where(line => line.Attributes.ContainsKey("Value")).Select(line => line.Body));
    }

    [Fact]
    public async Task Exports_the_query_or_slug_of_a_failed_address_call_unredacted()
    {
        using var receiver = OtlpReceiver.Start();

        // Unconfigured, so each call fails before a socket opens and writes its failure line.
        await ExportAsync(
            receiver,
            async host =>
            {
                var provider = host.Services.GetRequiredService<IAddressProvider>();
                await provider.SearchAsync(TypedQuery, TestContext.Current.CancellationToken);
                await provider.FindPropertyAsync(Slug, TestContext.Current.CancellationToken);
            },
            services: services => services.AddPlatformRaadtilbolig(new RaadtilboligOptions()));

        var lines = receiver.Logs.Where(line => line.Attributes.ContainsKey("QueryOrSlug")).ToList();
        Assert.Equal<object>([TypedQuery, Slug], lines.Select(line => line.Attributes["QueryOrSlug"]));
        Assert.All(lines, line => Assert.EndsWith($" for {line.Attributes["QueryOrSlug"]}", line.Body, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Names_the_service_and_the_environment()
    {
        using var receiver = OtlpReceiver.Start();

        await ExportAsync(receiver, LogMarker);

        Assert.All(receiver.LogResources, resource => Assert.Equal("finobo-api", resource["service.name"]));
        Assert.Equal("staging", Assert.Single(receiver.Logs, line => line.Body == "Marker").Attributes[SentryOtlpEndpoint.EnvironmentAttribute]);
    }

    [Fact]
    public async Task Exports_no_log_scope_even_where_configuration_asks_for_them()
    {
        using var receiver = OtlpReceiver.Start();

        await ExportAsync(
            receiver,
            host =>
            {
                var logger = host.Services.GetRequiredService<ILogger<SentryLogExportTests>>();
                using (logger.BeginScope(new Dictionary<string, object> { ["ScopeProbe"] = Email }))
                {
                    LogMarker(logger);
                }

                return Task.CompletedTask;
            },
            new Dictionary<string, string?> { ["Logging:OpenTelemetry:IncludeScopes"] = "true" });

        Assert.DoesNotContain("ScopeProbe", Assert.Single(receiver.Logs, line => line.Body == "Marker").Attributes.Keys);
        Assert.DoesNotContain("jane.doe", receiver.ShippedLogs, StringComparison.Ordinal);
    }

    private static Task ExportAsync(OtlpReceiver receiver, Action<ILogger> log) =>
        ExportAsync(receiver, host =>
        {
            log(host.Services.GetRequiredService<ILogger<SentryLogExportTests>>());
            return Task.CompletedTask;
        });

    // Stopping the host flushes every batch, so all it logged has reached the receiver once this returns.
    private static async Task ExportAsync(
        OtlpReceiver receiver,
        Func<PlatformTestHost, Task> log,
        Dictionary<string, string?>? settings = null,
        Action<IServiceCollection>? services = null)
    {
        var host = await PlatformTestHost.StartAsync(
            settings,
            environmentName: "Staging",
            configure: builder =>
            {
                builder.Services.Configure<SentryAspNetCoreOptions>(options =>
                {
                    options.Dsn = receiver.Dsn;
                    options.Transport = new CapturingSentryTransport();
                    options.AutoSessionTracking = false;
                });
                builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddProcessor<EndedSpans>());
                services?.Invoke(builder.Services);
            });

        await using (host)
        {
            await log(host);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Mail to {Email} about {Topic} in {{braces}} took {ElapsedMs,7:F1} ms")]
    private static partial void LogMail(ILogger logger, string email, string topic, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Error, Message = "Lookup failed")]
    private static partial void LogLookupFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Value {Value}")]
    private static partial void LogValue(ILogger logger, ProbeValue value);

    [LoggerMessage(Level = LogLevel.Information, Message = "Marker")]
    private static partial void LogMarker(ILogger logger);

    /// <summary>A value whose text cannot be read where it has none.</summary>
    private sealed record ProbeValue(string? Text)
    {
        public override string ToString() => Text ?? throw new InvalidOperationException("unreadable");
    }
}
