namespace FinoboPlatform.Infrastructure.HubSpot;

/// <summary>The portal the access token belongs to, read once per process; the guard handlers come and go.</summary>
internal sealed class HubSpotAccountPortal : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    // A string rather than a number, so the read is one reference and cannot tear between threads.
    private string? _portalId;

    /// <summary>The token's portal, read through <paramref name="read"/> until a read succeeds.</summary>
    // Only an answer is kept: a failed read stores nothing, so an outage does not stay cached.
    internal async Task<string> GetAsync(Func<CancellationToken, Task<string>> read, CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _portalId) is { } known)
        {
            return known;
        }

        await _gate.WaitAsync(cancellationToken);

        try
        {
            // Re-read inside the gate: the caller that held it may have stored the answer meanwhile.
            return Volatile.Read(ref _portalId) ?? Store(await read(cancellationToken));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Releases the read gate.</summary>
    public void Dispose() => _gate.Dispose();

    private string Store(string portalId)
    {
        Volatile.Write(ref _portalId, portalId);

        return portalId;
    }
}
