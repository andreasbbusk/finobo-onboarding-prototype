using System.Net;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Counts and 404s the requests the synthetic tenant's metadata handler does not answer.</summary>
internal sealed class RecordingOutboundRequests : HttpMessageHandler
{
    private int _count;

    /// <summary>How many requests reached it.</summary>
    internal int Count => Volatile.Read(ref _count);

    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _count);

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
