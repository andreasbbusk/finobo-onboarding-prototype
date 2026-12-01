using FinoboPlatform.Core.Identity;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Results;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for app-only Graph, faked at the port since the socket would need a token endpoint and a certificate.</summary>
internal sealed class ScriptedIdentityAdministration : IIdentityAdministration
{
    private readonly List<Guid> _revoked = [];

    private readonly List<(Guid AccountId, string Email)> _addresses = [];

    private readonly List<string> _calls = [];

    private readonly List<string> _lookups = [];

    /// <summary>The accounts whose sessions a revoke was asked for, in order.</summary>
    internal IReadOnlyList<Guid> Revoked => _revoked;

    /// <summary>The addresses a compensation asked the directory to resolve, in order.</summary>
    internal IReadOnlyList<string> Lookups => _lookups;

    /// <summary>The account <see cref="FindAccountAsync"/> answers with, or null for none.</summary>
    internal Guid? FoundAccount { get; set; }

    /// <summary>The addresses an email change asked to write, with the account, in order.</summary>
    internal IReadOnlyList<(Guid AccountId, string Email)> Addresses => _addresses;

    /// <summary>The port methods called, in order.</summary>
    internal IReadOnlyList<string> Calls => _calls;

    /// <summary>The failure every call answers with, or null for success.</summary>
    internal IdentityFailure? Failure { get; set; }

    /// <summary>The port method <see cref="Failure"/> applies to; null applies it to every call.</summary>
    internal string? FailingCall { get; set; }

    /// <inheritdoc/>
    public Task<IdentityResult> RevokeSessionsAsync(Guid accountId, CancellationToken cancellationToken)
    {
        _revoked.Add(accountId);

        return Task.FromResult(Answer(nameof(RevokeSessionsAsync)));
    }

    /// <inheritdoc/>
    public Task<IdentityResult> SetPasswordAsync(
        Guid accountId,
        string password,
        CancellationToken cancellationToken) =>
        Task.FromResult(Answer(nameof(SetPasswordAsync)));

    /// <inheritdoc/>
    public Task<IdentityResult> SetEmailAsync(
        Guid accountId,
        string email,
        CancellationToken cancellationToken)
    {
        _addresses.Add((accountId, email));

        return Task.FromResult(Answer(nameof(SetEmailAsync)));
    }

    /// <inheritdoc/>
    public Task<IdentityResult> SetNameAsync(
        Guid accountId,
        AccountName name,
        CancellationToken cancellationToken) =>
        Task.FromResult(Answer(nameof(SetNameAsync)));

    /// <inheritdoc/>
    public Task<IdentityResult> DeleteAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        Task.FromResult(Answer(nameof(DeleteAccountAsync)));

    /// <inheritdoc/>
    public Task<DirectoryLookup> FindAccountAsync(string email, CancellationToken cancellationToken)
    {
        _lookups.Add(email);
        _calls.Add(nameof(FindAccountAsync));

        return Task.FromResult(new DirectoryLookup(FoundAccount, FailureFor(nameof(FindAccountAsync))));
    }

    private IdentityResult Answer(string call)
    {
        _calls.Add(call);

        return FailureFor(call) is { } failure ? new IdentityResult(failure) : IdentityResult.Success;
    }

    private IdentityFailure? FailureFor(string call) =>
        FailingCall is null || string.Equals(FailingCall, call, StringComparison.Ordinal) ? Failure : null;
}
