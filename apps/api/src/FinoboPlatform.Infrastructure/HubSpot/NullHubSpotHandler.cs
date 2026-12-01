namespace FinoboPlatform.Infrastructure.HubSpot;

/// <summary>The silent stand-in at the socket: fails every call as not configured, so none passes for an answer.</summary>
internal sealed class NullHubSpotHandler : HttpMessageHandler
{
    /// <summary>Refuses the call.</summary>
    /// <exception cref="HubSpotException">Always, as <see cref="HubSpotFailureKind.NotConfigured"/>.</exception>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Task.FromException<HttpResponseMessage>(
            new HubSpotException(HubSpotMessageOptions.OperationOf(request), HubSpotFailureKind.NotConfigured));
    }
}
