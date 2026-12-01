using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Results;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Stands in for the provider's password-reset flow, scripted per step.</summary>
internal sealed class ScriptedIdentityPasswordReset : IIdentityPasswordReset
{
    /// <summary>The handle every accepted step answers with.</summary>
    internal const string IssuedContinuationToken = "scripted-reset-continuation";

    private readonly List<string> _calls = [];

    private readonly List<string> _presented = [];

    private readonly List<string> _codes = [];

    private readonly List<string> _passwords = [];

    /// <summary>Every call it received, named by the port method, in order.</summary>
    internal IReadOnlyList<string> Calls => _calls;

    /// <summary>An order shared with another seam, so a sequence spanning both can be pinned.</summary>
    internal CallJournal? Journal { get; set; }

    /// <summary>The handles it was presented, in order.</summary>
    internal IReadOnlyList<string> Presented => _presented;

    /// <summary>The codes <see cref="RedeemCodeAsync"/> was given, in order.</summary>
    internal IReadOnlyList<string> Codes => _codes;

    /// <summary>The passwords <see cref="SubmitPasswordAsync"/> was given, in order.</summary>
    internal IReadOnlyList<string> Passwords => _passwords;

    /// <summary>The address the last start was opened for.</summary>
    internal string? Started { get; private set; }

    /// <summary>The failure the scripted call answers with, or null for success.</summary>
    internal IdentityFailure? Failure { get; set; }

    /// <summary>The one port method <see cref="Failure"/> applies to, or null for all of them.</summary>
    internal string? FailingCall { get; set; }

    /// <summary>The handle a refusal carries back, or null to carry none.</summary>
    internal string? RefusalToken { get; set; }

    /// <summary>Set to answer an accepted step that carries no handle at all.</summary>
    internal bool WithoutHandle { get; set; }

    /// <inheritdoc/>
    public Task<PasswordResetResult> StartAsync(string email, CancellationToken cancellationToken)
    {
        Started = email;

        return Answer(nameof(StartAsync));
    }

    /// <inheritdoc/>
    public Task<PasswordResetResult> RedeemCodeAsync(
        string continuationToken,
        string code,
        CancellationToken cancellationToken)
    {
        _presented.Add(continuationToken);
        _codes.Add(code);

        return Answer(nameof(RedeemCodeAsync));
    }

    /// <inheritdoc/>
    public Task<PasswordResetResult> SubmitPasswordAsync(
        string continuationToken,
        string password,
        CancellationToken cancellationToken)
    {
        _presented.Add(continuationToken);
        _passwords.Add(password);

        return Answer(nameof(SubmitPasswordAsync));
    }

    private Task<PasswordResetResult> Answer(string call)
    {
        _calls.Add(call);
        Journal?.Record(call);

        if (FailureFor(call) is { } failure)
        {
            return Task.FromResult(new PasswordResetResult(RefusalToken, failure));
        }

        return Task.FromResult(new PasswordResetResult(
            WithoutHandle ? null : IssuedContinuationToken,
            Failure: null));
    }

    private IdentityFailure? FailureFor(string call) =>
        FailingCall is null || string.Equals(FailingCall, call, StringComparison.Ordinal) ? Failure : null;
}
