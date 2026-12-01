using System.Collections.Concurrent;
using System.Net;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for Sentry's OTLP endpoint and keeps every trace export request it receives.</summary>
internal sealed class CapturingOtlpHandler : HttpMessageHandler
{
    private readonly ConcurrentQueue<CapturedOtlpRequest> _requests = new();

    /// <summary>Every trace export request, in the order it was sent.</summary>
    internal IReadOnlyCollection<CapturedOtlpRequest> Requests => _requests;

    /// <summary>Every span the requests carried.</summary>
    internal IEnumerable<ExportedSpan> Spans => _requests.SelectMany(request => OtlpReader.Spans(request.Body));

    /// <summary>The attributes of every resource the requests carried.</summary>
    internal IEnumerable<IReadOnlyDictionary<string, object>> Resources =>
        _requests.SelectMany(request => OtlpReader.Resources(request.Body));

    /// <summary>Sends the host's OTLP exports to a handler of their own, so a test's made-up DSN reaches no real endpoint.</summary>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection CaptureExports(IServiceCollection services) =>
        services.Configure<OtlpExporterOptions>(options => options.HttpClientFactory = () => new HttpClient(new CapturingOtlpHandler()));

    // The exporter sends synchronously. A log export is answered and not kept, so a request a test counts is a trace's.
    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri?.AbsolutePath.EndsWith("/v1/logs", StringComparison.Ordinal) == true)
        {
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        using var body = new MemoryStream();
        request.Content?.CopyTo(body, context: null, cancellationToken);
        var auth = request.Headers.TryGetValues(SentryOtlpEndpoint.AuthHeader, out var values) ? values.Single() : null;
        _requests.Enqueue(new CapturedOtlpRequest(request.RequestUri, auth, body.ToArray()));
        return new HttpResponseMessage(HttpStatusCode.OK);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(Send(request, cancellationToken));
}
