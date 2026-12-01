namespace FinoboPlatform.Core.ServiceTokens.Administration;

/// <summary>
/// A revoke that matched no active token. Its own type so the CLI can tell it from a
/// database it could not reach.
/// </summary>
public sealed class ServiceTokenNotFoundException : Exception
{
    /// <summary>Names the id that matched nothing.</summary>
    public ServiceTokenNotFoundException(Guid tokenId)
        : base($"Service token not found or already revoked: {tokenId}")
    {
    }

    /// <inheritdoc/>
    public ServiceTokenNotFoundException()
    {
    }

    /// <inheritdoc/>
    public ServiceTokenNotFoundException(string message)
        : base(message)
    {
    }

    /// <inheritdoc/>
    public ServiceTokenNotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
