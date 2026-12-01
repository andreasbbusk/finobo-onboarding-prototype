using FinoboPlatform.Core.ServiceTokens.Verification;

namespace FinoboPlatform.Core.ServiceTokens.Interfaces;

/// <summary>
/// The two calls the guard hot path makes against <c>platform.service_token</c>. Split
/// from <see cref="IServiceTokenAdministrationStore"/> so a request cannot reach a mint.
/// </summary>
public interface IServiceTokenVerificationStore
{
    /// <summary>
    /// The active token carrying a hash. Expiry is deliberately not filtered — the
    /// verifier applies the policy, so the clock stays in one place.
    /// </summary>
    /// <returns>The row, or <c>null</c> when the secret is unknown, revoked or minted for another purpose.</returns>
    Task<ActiveServiceToken?> FindActiveByHashAsync(
        ServiceTokenPurpose purpose,
        string tokenHash,
        CancellationToken cancellationToken);

    /// <summary>Stamps a successful verification, which is how a rotation sees a caller move.</summary>
    Task TouchLastUsedAsync(Guid tokenId, CancellationToken cancellationToken);
}
