using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.Core.Auth.Interfaces;

/// <summary>Raises a person's revocation floor, a column outside the caller's own update grant.</summary>
public interface IRevocationFloorWriter
{
    /// <summary>Refuses the account's tokens issued before <paramref name="floor"/>.</summary>
    /// <exception cref="InternalErrorException">The write was refused.</exception>
    Task RaiseFloorAsync(Guid authUserId, DateTimeOffset floor, CancellationToken cancellationToken);
}
