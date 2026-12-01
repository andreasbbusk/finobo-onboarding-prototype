using FinoboPlatform.Infrastructure.Telemetry.Sentry;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>One OTLP export request as it reached the endpoint.</summary>
/// <param name="SentryAuth">The <see cref="SentryOtlpEndpoint.AuthHeader"/> header, where one was sent.</param>
/// <param name="Body">The protobuf-encoded <c>ExportTraceServiceRequest</c>.</param>
internal sealed record CapturedOtlpRequest(Uri? Uri, string? SentryAuth, byte[] Body);
