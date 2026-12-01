using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Graph;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Http.HttpClientLibrary;

namespace FinoboPlatform.UnitTests.Support.Hosts;

/// <summary>Answers the directory's Graph calls in place of the socket, counting attempts, under the real SDK.</summary>
internal sealed class DirectoryStub : IDisposable
{
    /// <summary>The error code every scripted refusal carries.</summary>
    internal const string RefusalCode = "Request_ResourceNotFound";

    /// <summary>The message every scripted refusal carries.</summary>
    internal const string RefusalMessage = "the directory refused";

    /// <summary>The id of the event every scripted 201 created.</summary>
    internal const string CreatedEventId = "AAMkAGI1AAAt9AHjAAA=";

    private readonly Handler _handler;

    private readonly HttpClient _http;

    private DirectoryStub(Handler handler)
    {
        _handler = handler;
        _http = new HttpClient(handler);

        Graph = new GraphServiceClient(
            new HttpClientRequestAdapter(new AnonymousAuthenticationProvider(), httpClient: _http));
    }

    /// <summary>The Graph client the subject calls through.</summary>
    internal GraphServiceClient Graph { get; }

    /// <summary>The stub itself, for a client built another way, such as behind Graph's production middleware.</summary>
    internal HttpMessageHandler Socket => _handler;

    /// <summary>How many requests it has answered.</summary>
    internal int Calls => _handler.Calls;

    /// <summary>The body of the last request it saw, so a payload can be asserted as sent.</summary>
    internal string? LastBody => _handler.LastBody;

    /// <summary>The address of the last request it saw, so a query can be asserted as sent.</summary>
    internal Uri? LastUri => _handler.LastUri;

    /// <summary>Completes once the first request has reached the directory.</summary>
    internal Task Reached => _handler.Reached.Task;

    /// <summary>A directory answering <paramref name="statuses"/> in turn, then repeating the last.</summary>
    internal static DirectoryStub Answering(params HttpStatusCode[] statuses) =>
        new(new Handler
        {
            Answer = (attempt, _) => Task.FromResult(Response(statuses[Math.Min(attempt, statuses.Length - 1)])),
        });

    /// <summary>
    /// A directory whose identity index answers <paramref name="ids"/> in turn, then repeats the
    /// last; a null entry is a page naming no account.
    /// </summary>
    internal static DirectoryStub Listing(params string?[] ids) =>
        new(new Handler { Answer = (attempt, _) => Task.FromResult(Page(ids[Math.Min(attempt, ids.Length - 1)])) });

    /// <summary>A Graph answering 200 with each of <paramref name="bodies"/> in turn, then repeating the last.</summary>
    internal static DirectoryStub Replying(params string[] bodies) =>
        new(new Handler { Answer = (attempt, _) => Task.FromResult(Ok(bodies[Math.Min(attempt, bodies.Length - 1)])) });

    /// <summary>A Graph answering 200 with each of <paramref name="bodies"/> in turn, then every later request with <paramref name="then"/>.</summary>
    internal static DirectoryStub ReplyingThen(Func<CancellationToken, Task<HttpResponseMessage>> then, params string[] bodies) =>
        new(new Handler { Answer = (attempt, token) => attempt < bodies.Length ? Task.FromResult(Ok(bodies[attempt])) : then(token) });

    /// <summary>A Graph answering <paramref name="status"/> with <paramref name="body"/> as <paramref name="mediaType"/>, as a gateway in front of it can.</summary>
    internal static DirectoryStub Returning(HttpStatusCode status, string mediaType, string body) =>
        new(new Handler
        {
            Answer = (_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) }),
        });

    /// <summary>A directory that cannot be reached at all.</summary>
    internal static DirectoryStub Failing(Func<Exception> failure) =>
        new(new Handler { Answer = (_, _) => throw failure() });

    /// <summary>A directory that accepts every request and never answers, until it is cancelled.</summary>
    internal static DirectoryStub Hanging() =>
        new(new Handler { Answer = (_, cancellationToken) => HangAsync(cancellationToken) });

    /// <inheritdoc/>
    public void Dispose()
    {
        _http.Dispose();
        _handler.Dispose();
    }

    /// <summary>Graph's answer with <paramref name="status"/>: an empty body, the created event, or a refusal.</summary>
    internal static HttpResponseMessage Response(HttpStatusCode status) =>
        new(status)
        {
            Content = new StringContent(
                status switch
                {
                    HttpStatusCode.NoContent or HttpStatusCode.OK => "{}",
                    HttpStatusCode.Created => $$"""{"id":"{{CreatedEventId}}"}""",
                    _ => $$$"""{"error":{"code":"{{{RefusalCode}}}","message":"{{{RefusalMessage}}}"}}""",
                },
                Encoding.UTF8,
                "application/json"),
        };

    /// <summary>Graph's <paramref name="status"/>, asking for a resend after <paramref name="retryAfter"/>.</summary>
    internal static HttpResponseMessage Throttled(HttpStatusCode status, TimeSpan retryAfter)
    {
        var response = Response(status);
        response.Headers.RetryAfter = new RetryConditionHeaderValue(retryAfter);

        return response;
    }

    /// <summary>Never answers, until <paramref name="cancellationToken"/> is cancelled.</summary>
    internal static async Task<HttpResponseMessage> HangAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

        throw new InvalidOperationException("An infinite delay ended without being cancelled.");
    }

    private static HttpResponseMessage Page(string? id) =>
        Ok(id is null ? """{"value":[]}""" : $$"""{"value":[{"id":"{{id}}"}]}""");

    private static HttpResponseMessage Ok(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class Handler : HttpMessageHandler
    {
        internal required Func<int, CancellationToken, Task<HttpResponseMessage>> Answer { get; init; }

        internal int Calls { get; private set; }

        internal string? LastBody { get; private set; }

        internal Uri? LastUri { get; private set; }

        internal TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            LastUri = request.RequestUri;

            if (request.Content is { } content)
            {
                LastBody = await content.ReadAsStringAsync(cancellationToken);
            }

            Reached.TrySetResult();

            // Graph's retry handler resends a clone of the answer's request, so without one it never resends.
            var response = await Answer(Calls++, cancellationToken);
            response.RequestMessage ??= request;

            return response;
        }
    }
}
