namespace FinoboPlatform.Core.Auth.Interfaces;

/// <summary>The auth module's own read of a caller's person row, so it need not depend on the person module's repository.</summary>
public interface IPersonContactLookup
{
    /// <summary>The account's contact details.</summary>
    /// <returns><see langword="null"/> where the account has no person row.</returns>
    Task<PersonContact?> FindContactAsync(Guid authUserId, CancellationToken cancellationToken);
}
