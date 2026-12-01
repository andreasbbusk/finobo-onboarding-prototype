using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Identity;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Results;
using FinoboPlatform.Core.Identity.Sessions;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>Fills the identity ports for a subject that must reach none; it throws so a stray call fails.</summary>
internal sealed class UnreachableIdentityProvider
    : IIdentityProvider, IIdentityAdministration, IRevocationFloorWriter
{
    /// <inheritdoc/>
    public Task RaiseFloorAsync(Guid authUserId, DateTimeOffset floor, CancellationToken cancellationToken) =>
        throw Unreached(nameof(RaiseFloorAsync));

    /// <inheritdoc/>
    public Task<IdentityResult<IdentitySession>> SignInWithPasswordAsync(
        string email,
        string password,
        CancellationToken cancellationToken) =>
        throw Unreached(nameof(SignInWithPasswordAsync));

    /// <inheritdoc/>
    public Task<IdentityResult<IdentitySession>> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken) =>
        throw Unreached(nameof(RefreshAsync));

    /// <inheritdoc/>
    public Task<IdentityResult> RevokeSessionsAsync(Guid accountId, CancellationToken cancellationToken) =>
        throw Unreached(nameof(RevokeSessionsAsync));

    /// <inheritdoc/>
    public Task<IdentityResult> SetPasswordAsync(
        Guid accountId,
        string password,
        CancellationToken cancellationToken) =>
        throw Unreached(nameof(SetPasswordAsync));

    /// <inheritdoc/>
    public Task<IdentityResult> SetEmailAsync(
        Guid accountId,
        string email,
        CancellationToken cancellationToken) =>
        throw Unreached(nameof(SetEmailAsync));

    /// <inheritdoc/>
    public Task<IdentityResult> SetNameAsync(
        Guid accountId,
        AccountName name,
        CancellationToken cancellationToken) =>
        throw Unreached(nameof(SetNameAsync));

    /// <inheritdoc/>
    public Task<IdentityResult> DeleteAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        throw Unreached(nameof(DeleteAccountAsync));

    /// <inheritdoc/>
    public Task<DirectoryLookup> FindAccountAsync(string email, CancellationToken cancellationToken) =>
        throw Unreached(nameof(FindAccountAsync));

    private static InvalidOperationException Unreached(string call) =>
        new($"The subject under test reached the identity provider at {call}, which it is not expected to.");
}
