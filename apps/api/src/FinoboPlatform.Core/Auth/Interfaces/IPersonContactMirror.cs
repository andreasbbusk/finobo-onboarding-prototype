using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.Core.Auth.Interfaces;

/// <summary>Keeps the person row's contact details in step with the account; every module reads the row.</summary>
public interface IPersonContactMirror
{
    /// <summary>Writes the email onto the account's person row, leaving the phone as it is.</summary>
    /// <returns><see langword="false"/> where the account has no person row.</returns>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task<bool> MirrorEmailAsync(Guid authUserId, string? email, CancellationToken cancellationToken);
}
