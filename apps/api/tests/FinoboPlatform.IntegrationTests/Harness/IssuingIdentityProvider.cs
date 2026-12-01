using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Results;
using FinoboPlatform.Core.Identity.Sessions;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>A tenant that accepts every password and issues a session naming one account.</summary>
/// <param name="username">What the session carries as its sign-in address.</param>
internal sealed class IssuingIdentityProvider(Guid accountId, string? username) : IIdentityProvider
{
    /// <summary>The refresh token every issued session carries.</summary>
    internal const string IssuedRefreshToken = "harness-refresh-token";

    /// <inheritdoc/>
    public Task<IdentityResult<IdentitySession>> SignInWithPasswordAsync(
        string email,
        string password,
        CancellationToken cancellationToken) =>
        Task.FromResult(new IdentityResult<IdentitySession>(
            new IdentitySession(accountId, username, "harness-access-token", IssuedRefreshToken, ExpiresAt: null),
            Failure: null));

    /// <inheritdoc/>
    public Task<IdentityResult<IdentitySession>> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Only the sign-in is scripted.");
}
