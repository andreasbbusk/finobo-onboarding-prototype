namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Runs a callback once, before the first token grant, then sends the grant on.</summary>
/// <param name="beforeTheGrant">What to run while the grant is held.</param>
internal sealed class PausingBeforeTheTokenGrant(Func<Task> beforeTheGrant) : DelegatingHandler
{
    private const string TokenPath = "/oauth2/v2.0/token";

    private int _paused;

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.RequestUri?.AbsolutePath.EndsWith(TokenPath, StringComparison.Ordinal) == true
            && Interlocked.Exchange(ref _paused, 1) == 0)
        {
            await beforeTheGrant();
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
