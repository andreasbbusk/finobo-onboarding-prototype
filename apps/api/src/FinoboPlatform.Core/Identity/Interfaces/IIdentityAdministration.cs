using FinoboPlatform.Core.Identity.Results;

namespace FinoboPlatform.Core.Identity.Interfaces;

/// <summary>Account operations the platform performs on its own credential.</summary>
public interface IIdentityAdministration
{
    /// <summary>Revokes every refresh token; issued access tokens stay valid until they expire.</summary>
    Task<IdentityResult> RevokeSessionsAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Replaces the account's password with no forced change; revokes no session.</summary>
    Task<IdentityResult> SetPasswordAsync(Guid accountId, string password, CancellationToken cancellationToken);

    /// <summary>Sets the sign-in address with no ownership proof; the caller must have one.</summary>
    /// <returns>Success; the old address keeps signing in for a few minutes while the directory converges.</returns>
    Task<IdentityResult> SetEmailAsync(Guid accountId, string email, CancellationToken cancellationToken);

    /// <summary>Sets the given name, surname and display name, retrying while a just-created account reads as missing.</summary>
    Task<IdentityResult> SetNameAsync(Guid accountId, AccountName name, CancellationToken cancellationToken);

    /// <summary>Removes the account, retrying while the directory still reports it missing.</summary>
    Task<IdentityResult> DeleteAccountAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>The account <paramref name="email"/> signs in on, polled because the index lags the write.</summary>
    /// <returns>No account where the directory holds none or its index has not caught up in time.</returns>
    Task<DirectoryLookup> FindAccountAsync(string email, CancellationToken cancellationToken);
}
