using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Xunit;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for Resend at the socket, so the SDK and its HttpClient run for real.</summary>
internal sealed class ScriptedResendHandler(
    Func<CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    /// <summary>The body Resend answers an accepted send with.</summary>
    internal const string Accepted = """{"id":"49a3999c-0ce1-4ea6-ab68-afcd6dc2e794"}""";

    private readonly List<ResendCall> _calls = [];

    // Concurrent sends record their calls from several threads.
    private readonly Lock _gate = new();

    /// <summary>Every request that reached the handler, in order.</summary>
    internal IReadOnlyList<ResendCall> Calls
    {
        get
        {
            lock (_gate)
            {
                return [.. _calls];
            }
        }
    }

    /// <summary>One slot per send <see cref="HoldingFirst"/> holds, in arrival order.</summary>
    private IReadOnlyList<HeldSend> Held { get; init; } = [];

    /// <summary>A handler that answers every request the same way.</summary>
    internal static ScriptedResendHandler Answering(HttpStatusCode status, string body) =>
        new(_ => Task.FromResult(Response(status, body)));

    /// <summary>A handler that accepts every send.</summary>
    internal static ScriptedResendHandler Accepting() => Answering(HttpStatusCode.OK, Accepted);

    /// <summary>A handler that holds the first <paramref name="sends"/> sends until the test answers them, and accepts every later send at once.</summary>
    internal static ScriptedResendHandler HoldingFirst(int sends) =>
        new(_ => Task.FromResult(Response(HttpStatusCode.OK, Accepted)))
        {
            Held = [.. Enumerable.Range(0, sends).Select(_ => new HeldSend())],
        };

    /// <summary>A handler that refuses every send with <paramref name="status"/>.</summary>
    internal static ScriptedResendHandler Refusing(HttpStatusCode status) => Answering(status, RefusalBody(status));

    /// <summary>A handler that refuses the first <paramref name="refusals"/> sends with a 500, then accepts every send.</summary>
    internal static ScriptedResendHandler AcceptingAfter(int refusals)
    {
        var answered = 0;

        return new(_ => Task.FromResult(
            ++answered <= refusals
                ? Response(HttpStatusCode.InternalServerError, RefusalBody(HttpStatusCode.InternalServerError))
                : Response(HttpStatusCode.OK, Accepted)));
    }

    /// <summary>A handler that never connects.</summary>
    internal static ScriptedResendHandler Unreachable() =>
        new(_ => throw new HttpRequestException("connection refused"));

    /// <summary>A handler that answers only after five seconds, so the client's deadline ends the send first.</summary>
    internal static ScriptedResendHandler Stalling() =>
        new(async token =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), token);

            return Response(HttpStatusCode.OK, Accepted);
        });

    /// <summary>One JSON response.</summary>
    internal static HttpResponseMessage Response(HttpStatusCode status, string body) =>
        new(status)
        {
            Content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };

    /// <summary>Completes once every send <see cref="HoldingFirst"/> holds has reached the handler.</summary>
    internal Task WaitForHeldSendsAsync() =>
        Task.WhenAll(Held.Select(send => send.Arrived.Task)).WaitAsync(TestContext.Current.CancellationToken);

    /// <summary>Refuses the held send that arrived at <paramref name="arrival"/>, counting from zero.</summary>
    internal void RefuseHeld(int arrival, HttpStatusCode status) =>
        Held[arrival].Answer.SetResult(Response(status, RefusalBody(status)));

    /// <summary>Accepts every held send not yet answered.</summary>
    internal void AcceptHeldSends()
    {
        foreach (var send in Held.Where(send => !send.Answer.Task.IsCompleted))
        {
            send.Answer.SetResult(Response(HttpStatusCode.OK, Accepted));
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var arrival = Record(new ResendCall(
            request.Method,
            request.RequestUri,
            request.Headers.Authorization?.ToString(),
            request.Headers.TryGetValues("Idempotency-Key", out var keys) ? string.Concat(keys) : null,
            request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));

        return arrival < Held.Count
            ? await Held[arrival].HoldAsync(cancellationToken)
            : await respond(cancellationToken);
    }

    // The SDK takes the status from the error body rather than the response line.
    private static string RefusalBody(HttpStatusCode status) =>
        $$"""{"statusCode":{{(int)status}},"name":"application_error","message":"nope"}""";

    private int Record(ResendCall call)
    {
        lock (_gate)
        {
            _calls.Add(call);
            return _calls.Count - 1;
        }
    }

    /// <summary>One held send: when it reached the handler, and the answer the test gives it.</summary>
    private sealed class HeldSend
    {
        /// <summary>Completes when the send reaches the handler.</summary>
        internal TaskCompletionSource Arrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>The response the test answers the send with.</summary>
        internal TaskCompletionSource<HttpResponseMessage> Answer { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Signals the arrival and waits for the test's answer.</summary>
        internal Task<HttpResponseMessage> HoldAsync(CancellationToken cancellationToken)
        {
            Arrived.SetResult();
            return Answer.Task.WaitAsync(cancellationToken);
        }
    }
}
