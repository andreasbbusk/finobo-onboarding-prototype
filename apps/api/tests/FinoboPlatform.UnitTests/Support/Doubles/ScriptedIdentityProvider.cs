using FinoboPlatform.Core.Identity;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Results;
using FinoboPlatform.Core.Identity.Sessions;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Stands in for the identity provider on both ports, since a service under test reaches both in one call.</summary>
internal sealed class ScriptedIdentityProvider : IIdentityProvider, IIdentityAdministration
{
    private readonly List<string> _calls = [];

    /// <summary>Every call it received, named by the port method, in order.</summary>
    internal IReadOnlyList<string> Calls => _calls;

    /// <summary>An order shared with another seam, so a sequence spanning both can be pinned.</summary>
    internal CallJournal? Journal { get; set; }

    /// <summary>What every session-issuing call answers with unless it is made to fail.</summary>
    internal IdentitySession Session { get; set; } = IdentityFixtures.Session();

    /// <summary>The failure every call answers with, or null for success.</summary>
    internal IdentityFailure? Failure { get; set; }

    /// <summary>The port method <see cref="Failure"/> applies to; null applies it to every call.</summary>
    internal string? FailingCall { get; set; }

    /// <summary>The address and password of every sign-in attempt, in order.</summary>
    internal IReadOnlyList<(string Address, string Password)> SignIns => _signIns;

    /// <summary>The passwords <see cref="SetPasswordAsync"/> was asked to write, in order.</summary>
    internal IReadOnlyList<string> Written => _written;

    /// <summary>The accounts <see cref="RevokeSessionsAsync"/> was asked to revoke, in order.</summary>
    internal IReadOnlyList<Guid> Revoked => _revoked;

    /// <summary>The addresses <see cref="SetEmailAsync"/> was asked to write, with the account.</summary>
    internal IReadOnlyList<(Guid AccountId, string Email)> Addresses => _addresses;

    /// <summary>The names <see cref="SetNameAsync"/> was asked to write, with the account.</summary>
    internal IReadOnlyList<(Guid AccountId, AccountName Name)> Names => _names;

    /// <summary>What <see cref="SetNameAsync"/> throws instead of answering, or null to answer.</summary>
    internal Exception? NamingFault { get; set; }

    /// <summary>Run at the moment <see cref="SetNameAsync"/> is called, before it answers.</summary>
    internal Action? WhenNamed { get; set; }

    /// <summary>The addresses <see cref="FindAccountAsync"/> was asked to resolve, in order.</summary>
    internal IReadOnlyList<string> Lookups => _lookups;

    /// <summary>The account <see cref="FindAccountAsync"/> answers with, or null for none.</summary>
    internal Guid? FoundAccount { get; set; }

    private readonly List<Guid> _revoked = [];

    private readonly List<string> _lookups = [];

    private readonly List<(Guid AccountId, string Email)> _addresses = [];

    private readonly List<(Guid AccountId, AccountName Name)> _names = [];

    private readonly List<(string Address, string Password)> _signIns = [];

    private readonly List<string> _written = [];

    /// <inheritdoc/>
    public Task<IdentityResult<IdentitySession>> SignInWithPasswordAsync(
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        _signIns.Add((email, password));

        return Granted(nameof(SignInWithPasswordAsync));
    }

    /// <inheritdoc/>
    public Task<IdentityResult<IdentitySession>> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken) =>
        Granted(nameof(RefreshAsync));

    /// <inheritdoc/>
    public Task<IdentityResult> RevokeSessionsAsync(Guid accountId, CancellationToken cancellationToken)
    {
        _revoked.Add(accountId);

        return Answer(nameof(RevokeSessionsAsync));
    }

    /// <inheritdoc/>
    public Task<IdentityResult> SetPasswordAsync(
        Guid accountId,
        string password,
        CancellationToken cancellationToken)
    {
        _written.Add(password);

        return Answer(nameof(SetPasswordAsync));
    }

    /// <inheritdoc/>
    public Task<IdentityResult> SetEmailAsync(
        Guid accountId,
        string email,
        CancellationToken cancellationToken)
    {
        _addresses.Add((accountId, email));

        return Answer(nameof(SetEmailAsync));
    }

    /// <inheritdoc/>
    public Task<IdentityResult> SetNameAsync(
        Guid accountId,
        AccountName name,
        CancellationToken cancellationToken)
    {
        _names.Add((accountId, name));
        WhenNamed?.Invoke();

        return NamingFault is { } fault ? throw fault : Answer(nameof(SetNameAsync));
    }

    /// <inheritdoc/>
    public Task<IdentityResult> DeleteAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        Answer(nameof(DeleteAccountAsync));

    /// <inheritdoc/>
    public Task<DirectoryLookup> FindAccountAsync(string email, CancellationToken cancellationToken)
    {
        _lookups.Add(email);
        _calls.Add(nameof(FindAccountAsync));
        Journal?.Record(nameof(FindAccountAsync));

        return Task.FromResult(new DirectoryLookup(FoundAccount, FailureFor(nameof(FindAccountAsync))));
    }

    private Task<IdentityResult> Answer(string call)
    {
        _calls.Add(call);
        Journal?.Record(call);

        return Task.FromResult(FailureFor(call) is { } failure
            ? new IdentityResult(failure)
            : IdentityResult.Success);
    }

    private Task<IdentityResult<IdentitySession>> Granted(string call)
    {
        _calls.Add(call);
        Journal?.Record(call);

        return Task.FromResult(FailureFor(call) is { } failure
            ? new IdentityResult<IdentitySession>(Value: null, failure)
            : new IdentityResult<IdentitySession>(Session, Failure: null));
    }

    private IdentityFailure? FailureFor(string call) =>
        FailingCall is null || string.Equals(FailingCall, call, StringComparison.Ordinal) ? Failure : null;
}
