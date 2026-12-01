namespace FinoboPlatform.Core.Auth.Interfaces;

/// <summary>
/// Maps an authenticated caller onto the <c>platform.person</c> row that keys everything
/// they own. In <c>Core</c> because onboarding, otp and calculators all need it.
/// </summary>
public interface IPersonDirectory
{
    /// <summary>
    /// The person row that keys everything an account owns. The implementation runs in the
    /// caller's own scope, so the <c>person: select own</c> policy is what makes it safe.
    /// </summary>
    /// <returns>The person id, or <see langword="null"/> when the account has no person row yet.</returns>
    /// <exception cref="Errors.InternalErrorException">The read was refused — deliberately not "no row".</exception>
    Task<Guid?> FindPersonIdAsync(Guid authUserId, CancellationToken cancellationToken);
}
