using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.Core.Auth.Interfaces;

/// <summary>Provisioning and linking are separate because a person row can exist before any account is attached.</summary>
public interface IPersonProvisioner
{
    /// <summary>Creates the account's person row unless it already has one.</summary>
    /// <returns>The person id, whether created or found.</returns>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task<Guid> ProvisionAsync(ProvisionedIdentity identity, CancellationToken cancellationToken);

    /// <summary>Creates a person row with no account attached, for a registration or a pre-account case.</summary>
    /// <returns>The new person's id; never deduplicated by address (D141).</returns>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task<Guid> CreateAsync(UnclaimedPerson person, CancellationToken cancellationToken);

    /// <summary>Attaches an account to a person row that has none and still holds <paramref name="email"/>.</summary>
    /// <exception cref="ConflictException">The row already carries an account, holds another email, or does not exist.</exception>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task LinkAsync(Guid personId, Guid authUserId, string email, CancellationToken cancellationToken);

    /// <summary>Detaches the account and keeps the person row.</summary>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task UnlinkAsync(Guid authUserId, CancellationToken cancellationToken);
}
