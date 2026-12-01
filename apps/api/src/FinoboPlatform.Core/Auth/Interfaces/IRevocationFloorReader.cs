namespace FinoboPlatform.Core.Auth.Interfaces;

/// <summary>Reads a person's revocation floor in its own unit of work, since the guard runs before any module opens one.</summary>
public interface IRevocationFloorReader
{
    /// <summary>The instant before which the account's access tokens are refused.</summary>
    /// <returns><see langword="null"/> where nothing was revoked or the account has no person row.</returns>
    Task<DateTimeOffset?> FindFloorAsync(Guid authUserId, CancellationToken cancellationToken);
}
