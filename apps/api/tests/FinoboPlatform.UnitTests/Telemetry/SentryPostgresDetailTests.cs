using System.Text;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Npgsql;
using Sentry.Extensibility;
using Sentry.Protocol.Envelopes;
using Xunit;

namespace FinoboPlatform.UnitTests.Telemetry;

/// <summary>
/// The repositories' <c>InternalErrorException</c> wrap through the host's BeforeSend. Sentry serializes the
/// inner <c>PostgresException</c>'s message and <c>Data["Detail"]</c>, and an error event keeps that row to
/// debug the failure, so the scrubber has to take out what never ships: a CPR in it.
/// </summary>
public sealed class SentryPostgresDetailTests
{
    private const string Cpr = "0101901234";

    [Theory]
    [InlineData($"Failing row contains ({Cpr}, secret-address, 3600.00).")]
    [InlineData($$"""Failing row contains ("{{Cpr}} secret)", 3600.00).""")]
    [InlineData($"Failing row contains (line1\n{Cpr}, 3600.00).")]
    [InlineData($"Fejlende række indeholder ({Cpr}, secret-address, 3600.00).")]
    public Task Ships_postgres_row_values_on_the_event_without_a_cpr_in_them(string detail) =>
        CaptureAndAssert(detail);

    private static async Task CaptureAndAssert(string detail)
    {
        PiiRedaction.EnsureRulesLoaded();
        var transport = new CapturingTransport();
        var options = new SentryOptions
        {
            Dsn = "https://examplePublicKey@o0.ingest.sentry.io/0",
            Transport = transport,
            AutoSessionTracking = false,
        };
        options.SetBeforeSend(SentryPiiScrubber.ScrubEvent);

        using var client = new SentryClient(options);
        client.CaptureException(new InternalErrorException(
            "Failed to fetch person data",
            Refused(detail)));
        await client.FlushAsync(TimeSpan.FromSeconds(5));

        var shipped = Assert.Single(transport.Payloads);

        Assert.Contains("Failed to fetch person data", shipped, StringComparison.Ordinal);
        Assert.Contains("42501", shipped, StringComparison.Ordinal);
        Assert.Contains("permission denied for table person", shipped, StringComparison.Ordinal);
        Assert.Contains("3600.00", shipped, StringComparison.Ordinal);
        Assert.Contains(PiiRedaction.Filtered, shipped, StringComparison.Ordinal);
        Assert.DoesNotContain(Cpr, shipped, StringComparison.Ordinal);
    }

    private static PostgresException Refused(string detail) =>
        new(
            "permission denied for table person",
            "ERROR",
            "ERROR",
            "42501",
            detail: detail);

    private sealed class CapturingTransport : ITransport
    {
        internal List<string> Payloads { get; } = [];

        public async Task SendEnvelopeAsync(Envelope envelope, CancellationToken cancellationToken = default)
        {
            using var stream = new MemoryStream();
            await envelope.SerializeAsync(stream, logger: null, cancellationToken);
            Payloads.Add(Encoding.UTF8.GetString(stream.ToArray()));
        }
    }
}
