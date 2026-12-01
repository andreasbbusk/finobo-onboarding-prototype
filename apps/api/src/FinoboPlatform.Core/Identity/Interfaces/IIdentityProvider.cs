using FinoboPlatform.Core.Identity.Results;
using FinoboPlatform.Core.Identity.Sessions;

namespace FinoboPlatform.Core.Identity.Interfaces;

/// <summary>Issues customer sessions, acting as the customer's own client.</summary>
public interface IIdentityProvider
{
    /// <summary>Exchanges an address and password for a session.</summary>
    /// <returns>The session, or a failure; every client-side refusal carries the same code.</returns>
    Task<IdentityResult<IdentitySession>> SignInWithPasswordAsync(
        string email,
        string password,
        CancellationToken cancellationToken);

    /// <summary>Exchanges a refresh token for a fresh session.</summary>
    /// <returns>A session carrying a new refresh token, or a failure.</returns>
    Task<IdentityResult<IdentitySession>> RefreshAsync(string refreshToken, CancellationToken cancellationToken);
}
