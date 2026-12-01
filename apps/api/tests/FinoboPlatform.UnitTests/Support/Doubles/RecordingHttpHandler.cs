using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using FinoboPlatform.Infrastructure.Http;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>
/// Answers from a script and keeps every request, retries included. A primary handler rather than
/// a fake client, so what it records came through the real registered HttpClient.
/// </summary>
internal sealed class RecordingHttpHandler(
    Func<RecordedRequest, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    private readonly List<RecordedRequest> _requests = [];

    private readonly Lock _gate = new();

    /// <summary>Every request that reached the handler, in order; locked, as the rates calls arrive together.</summary>
    internal IReadOnlyList<RecordedRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>A handler that answers every request the same way.</summary>
    internal static RecordingHttpHandler Answering(HttpStatusCode status, string body) =>
        new((_, _) => Task.FromResult(Response(status, body)));

    /// <summary>One JSON response, for a script that varies its answers.</summary>
    internal static HttpResponseMessage Response(HttpStatusCode status, string body) =>
        new(status)
        {
            Content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };

    /// <summary>A 200 whose body never arrives, for a stall after the headers.</summary>
    internal static HttpResponseMessage StalledBody() => new(HttpStatusCode.OK) { Content = new StalledContent() };

    /// <summary>Records the request, then answers it from the script.</summary>
    /// <exception cref="InvalidOperationException">The request carried no URI.</exception>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Read before the body, since buffering the body gives any request a length.
        var contentLength = request.Content?.Headers.ContentLength;
        var body = request.Content is null
            ? null
            : await request.Content.ReadAsStringAsync(cancellationToken);

        return await respond(Record(request, body, contentLength), cancellationToken);
    }

    private RecordedRequest Record(HttpRequestMessage request, string? body, long? contentLength)
    {
        lock (_gate)
        {
            var recorded = new RecordedRequest(
                _requests.Count,
                request.Method,
                request.RequestUri ?? throw new InvalidOperationException("The request carried no URI."),
                request.Headers.Authorization?.ToString(),
                body,
                contentLength,
                SpanUrl(request));

            _requests.Add(recorded);

            return recorded;
        }
    }

    // No handler at the socket starts a span here, so the request's template is applied as the tracing applies it.
    private static string? SpanUrl(HttpRequestMessage request)
    {
        using var span = new Activity(nameof(RecordingHttpHandler));
        UrlTemplate.Apply(span, request);

        return span.GetTagItem(UrlTemplate.FullUrlAttribute) as string;
    }
}
