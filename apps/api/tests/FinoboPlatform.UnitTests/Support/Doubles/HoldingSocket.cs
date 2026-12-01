using System.Net;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Holds each request until released, counting how many it holds at once, except those <c>answer</c> answers at once.</summary>
internal sealed class HoldingSocket(Func<HttpRequestMessage, HttpResponseMessage?> answer) : HttpMessageHandler
{
    private readonly Lock _gate = new();

    private readonly List<string> _paths = [];

    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private int _held;

    private int _mostHeld;

    /// <summary>A socket that holds every request.</summary>
    internal HoldingSocket()
        : this(_ => null)
    {
    }

    /// <summary>The most requests it has held at once.</summary>
    internal int MostHeld
    {
        get
        {
            lock (_gate)
            {
                return _mostHeld;
            }
        }
    }

    /// <summary>The path of every request that reached it, in order.</summary>
    internal IReadOnlyList<string> Paths
    {
        get
        {
            lock (_gate)
            {
                return [.. _paths];
            }
        }
    }

    /// <summary>Answers every held request, and every later one, with 200.</summary>
    internal void Release() => _released.TrySetResult();

    /// <summary>Answers <paramref name="request"/> at once if the script does, or once released.</summary>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var response = Arrive(request) ?? await HoldAsync(cancellationToken);

        // Graph's retry handler resends a clone of the answer's request, so without one it never resends.
        response.RequestMessage = request;

        return response;
    }

    private HttpResponseMessage? Arrive(HttpRequestMessage request)
    {
        lock (_gate)
        {
            _paths.Add(request.RequestUri!.AbsolutePath);
        }

        return answer(request);
    }

    private async Task<HttpResponseMessage> HoldAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _mostHeld = Math.Max(_mostHeld, ++_held);
        }

        try
        {
            await _released.Task.WaitAsync(cancellationToken);

            return new HttpResponseMessage(HttpStatusCode.OK);
        }
        finally
        {
            lock (_gate)
            {
                _held--;
            }
        }
    }
}
