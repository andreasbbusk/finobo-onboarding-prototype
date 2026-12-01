using FinoboPlatform.Core.Identity;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Results;
using FinoboPlatform.Core.Identity.Sessions;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>The tenant's registration at the port, since this host measures Postgres; each account is fresh.</summary>
internal sealed class HarnessRegistration : IIdentityRegistration, IIdentityAdministration
{
    /// <summary>The handle every step that leaves a flow open answers with.</summary>
    internal const string ContinuationToken = "harness-continuation-token";

    private readonly List<Guid> _deleted = [];

    private readonly List<(Guid AccountId, AccountName Name)> _named = [];

    /// <summary>The names a finished registration wrote onto its account, in order.</summary>
    internal IReadOnlyList<(Guid AccountId, AccountName Name)> Named => _named;

    /// <summary>The accounts a rollback asked to delete, in order.</summary>
    internal IReadOnlyList<Guid> Deleted => _deleted;

    /// <summary>The account the last completed registration issued.</summary>
    internal Guid? IssuedAccountId { get; private set; }

    /// <summary>The password the last completed registration was finished with.</summary>
    internal string? IssuedPassword { get; private set; }

    /// <inheritdoc/>
    public Task<RegistrationResult> StartAsync(
        string email,
        string firstName,
        string lastName,
        CancellationToken cancellationToken) =>
        Task.FromResult(new RegistrationResult(ContinuationToken, Session: null, Failure: null));

    /// <inheritdoc/>
    public Task<RegistrationResult> ResendCodeAsync(string continuationToken, CancellationToken cancellationToken) =>
        Task.FromResult(new RegistrationResult(ContinuationToken, Session: null, Failure: null));

    /// <inheritdoc/>
    public Task<RegistrationResult> CompleteAsync(
        string continuationToken,
        string code,
        string password,
        CancellationToken cancellationToken)
    {
        var accountId = Guid.NewGuid();
        IssuedAccountId = accountId;
        IssuedPassword = password;

        var session = new IdentitySession(
            accountId,
            Username: null,
            HarnessTenant.TokenFor(accountId),
            "harness-refresh-token",
            ExpiresAt: null);

        return Task.FromResult(new RegistrationResult(ContinuationToken, session, Failure: null));
    }

    /// <inheritdoc/>
    public Task<IdentityResult> RevokeSessionsAsync(Guid accountId, CancellationToken cancellationToken) =>
        Task.FromResult(IdentityResult.Success);

    /// <inheritdoc/>
    public Task<IdentityResult> SetPasswordAsync(
        Guid accountId,
        string password,
        CancellationToken cancellationToken) =>
        Task.FromResult(IdentityResult.Success);

    /// <inheritdoc/>
    public Task<IdentityResult> SetEmailAsync(Guid accountId, string email, CancellationToken cancellationToken) =>
        Task.FromResult(IdentityResult.Success);

    /// <inheritdoc/>
    public Task<IdentityResult> SetNameAsync(Guid accountId, AccountName name, CancellationToken cancellationToken)
    {
        _named.Add((accountId, name));

        return Task.FromResult(IdentityResult.Success);
    }

    /// <inheritdoc/>
    public Task<IdentityResult> DeleteAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        _deleted.Add(accountId);

        return Task.FromResult(IdentityResult.Success);
    }

    /// <inheritdoc/>
    // Nothing here exercises the compensation.
    public Task<DirectoryLookup> FindAccountAsync(string email, CancellationToken cancellationToken) =>
        Task.FromResult(new DirectoryLookup(AccountId: null, Failure: null));
}
