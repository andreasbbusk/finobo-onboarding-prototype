using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Results;
using FinoboPlatform.Core.Identity.Sessions;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Stands in for the provider's sign-up flow, scripted per step.</summary>
internal sealed class ScriptedIdentityRegistration : IIdentityRegistration
{
    /// <summary>The handle every accepted step answers with.</summary>
    internal const string IssuedContinuationToken = "scripted-continuation";

    private readonly List<string> _calls = [];

    private readonly List<string> _codes = [];

    private readonly List<string> _passwords = [];

    private readonly List<string> _presented = [];

    /// <summary>Every call it received, named by the port method, in order.</summary>
    internal IReadOnlyList<string> Calls => _calls;

    /// <summary>The codes <see cref="CompleteAsync"/> was given, in order.</summary>
    internal IReadOnlyList<string> Codes => _codes;

    /// <summary>The passwords <see cref="CompleteAsync"/> was given, in order.</summary>
    internal IReadOnlyList<string> Passwords => _passwords;

    /// <summary>The handles it was presented, in order.</summary>
    internal IReadOnlyList<string> Presented => _presented;

    /// <summary>The attributes the last start carried.</summary>
    internal (string Email, string FirstName, string LastName)? Started { get; private set; }

    /// <summary>The session a completed registration answers with.</summary>
    internal IdentitySession Session { get; set; } = IdentityFixtures.Session();

    /// <summary>Set to answer a completed registration that carries no session.</summary>
    internal bool WithoutSession { get; set; }

    /// <summary>The failure the scripted call answers with, or null for success.</summary>
    internal IdentityFailure? Failure { get; set; }

    /// <summary>The one port method <see cref="Failure"/> applies to, or null for all of them.</summary>
    internal string? FailingCall { get; set; }

    /// <summary>Whether a scripted <see cref="CompleteAsync"/> failure is the code's own step.</summary>
    internal bool CodeRefused { get; set; }

    /// <summary>The handle a refusal carries back, or null to carry none.</summary>
    internal string? RefusalToken { get; set; }

    /// <inheritdoc/>
    public Task<RegistrationResult> StartAsync(
        string email,
        string firstName,
        string lastName,
        CancellationToken cancellationToken)
    {
        Started = (email, firstName, lastName);

        return Answer(nameof(StartAsync), session: null);
    }

    /// <inheritdoc/>
    public Task<RegistrationResult> ResendCodeAsync(string continuationToken, CancellationToken cancellationToken)
    {
        _presented.Add(continuationToken);

        return Answer(nameof(ResendCodeAsync), session: null);
    }

    /// <inheritdoc/>
    public Task<RegistrationResult> CompleteAsync(
        string continuationToken,
        string code,
        string password,
        CancellationToken cancellationToken)
    {
        _presented.Add(continuationToken);
        _codes.Add(code);
        _passwords.Add(password);

        return Answer(nameof(CompleteAsync), WithoutSession ? null : Session);
    }

    private Task<RegistrationResult> Answer(string call, IdentitySession? session)
    {
        _calls.Add(call);

        if (FailureFor(call) is { } failure)
        {
            return Task.FromResult(new RegistrationResult(
                RefusalToken,
                Session: null,
                failure,
                CodeRefused && string.Equals(call, nameof(CompleteAsync), StringComparison.Ordinal)));
        }

        return Task.FromResult(new RegistrationResult(IssuedContinuationToken, session, Failure: null));
    }

    private IdentityFailure? FailureFor(string call) =>
        FailingCall is null || string.Equals(FailingCall, call, StringComparison.Ordinal) ? Failure : null;
}
