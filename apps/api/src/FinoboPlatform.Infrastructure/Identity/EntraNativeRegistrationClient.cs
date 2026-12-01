using System.Text.Json;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Results;
using FinoboPlatform.Infrastructure.Identity.Payloads;

namespace FinoboPlatform.Infrastructure.Identity;

/// <summary>The native-authentication sign-up flow. See <c>docs/api/shared/entra.md</c>.</summary>
internal sealed class EntraNativeRegistrationClient(
    NativeAuthenticationTransport transport,
    EntraOptions options,
    TimeProvider clock) : IIdentityRegistration
{
    private const string StartPath = "signup/v1.0/start";

    private const string ChallengePath = "signup/v1.0/challenge";

    private const string ContinuePath = "signup/v1.0/continue";

    private const string TokenPath = "oauth2/v2.0/token";

    /// <inheritdoc/>
    public async Task<RegistrationResult> StartAsync(
        string email,
        string firstName,
        string lastName,
        CancellationToken cancellationToken)
    {
        var started = await transport
            .PostAsync(StartPath, StartForm(email, firstName, lastName), cancellationToken);

        return started.IsSuccess
            ? await ChallengeAsync(NativeAuthenticationTransport.ContinuationOf(started.Payload), cancellationToken)
            : Refused(started);
    }

    /// <inheritdoc/>
    public Task<RegistrationResult> ResendCodeAsync(string continuationToken, CancellationToken cancellationToken) =>
        ChallengeAsync(continuationToken, cancellationToken);

    /// <inheritdoc/>
    public async Task<RegistrationResult> CompleteAsync(
        string continuationToken,
        string code,
        string password,
        CancellationToken cancellationToken)
    {
        var redeemed = await transport
            .PostAsync(ContinuePath, CodeForm(continuationToken, code), cancellationToken);

        // The tenant asks for the password after the code (D145); any other refusal is the code's.
        if (!redeemed.IsSuccess)
        {
            return redeemed.Failure.Code == IdentityErrorCodes.CredentialRequired
                ? await CredentialAsync(redeemed, password, cancellationToken)
                : Refused(redeemed, codeRefused: true);
        }

        return await GrantAsync(redeemed, password, cancellationToken);
    }

    private async Task<RegistrationResult> ChallengeAsync(
        string? continuationToken,
        CancellationToken cancellationToken)
    {
        var challenged = await transport
            .PostAsync(ChallengePath, ChallengeForm(continuationToken), cancellationToken);

        return challenged.IsSuccess
            ? new(NativeAuthenticationTransport.ContinuationOf(challenged.Payload), Session: null, Failure: null)
            : Refused(challenged);
    }

    /// <summary>Supplies the password the tenant asked for, then exchanges the flow for a session.</summary>
    private async Task<RegistrationResult> CredentialAsync(
        NativeAuthenticationAnswer asked,
        string password,
        CancellationToken cancellationToken)
    {
        var supplied = await transport
            .PostAsync(
                ContinuePath,
                PasswordForm(NativeAuthenticationTransport.ContinuationOf(asked.Payload), password),
                cancellationToken);

        return supplied.IsSuccess
            ? await GrantAsync(supplied, password, cancellationToken)
            : Refused(supplied);
    }

    /// <summary>Exchanges a finished registration's handle for the session it earned.</summary>
    private async Task<RegistrationResult> GrantAsync(
        NativeAuthenticationAnswer finished,
        string password,
        CancellationToken cancellationToken)
    {
        var granted = await transport
            .PostAsync(
                TokenPath,
                GrantForm(NativeAuthenticationTransport.ContinuationOf(finished.Payload), password),
                cancellationToken);

        if (!granted.IsSuccess)
        {
            return Refused(granted);
        }

        var session = NativeAuthenticationTransport.SessionOf(granted.Payload, clock);

        return new(
            NativeAuthenticationTransport.ContinuationOf(granted.Payload),
            session.Value,
            session.Failure);
    }

    // A refused step still returns the handle a retry must carry.
    private static RegistrationResult Refused(NativeAuthenticationAnswer answer, bool codeRefused = false) =>
        new(
            NativeAuthenticationTransport.ContinuationOf(answer.Payload),
            Session: null,
            answer.Failure ?? NativeAuthenticationTransport.Unreadable,
            codeRefused);

    // Sent up front: the tenant's required-attribute set is configuration this platform cannot
    // read. It drops attributes its flow does not collect, so Registration also writes them over Graph.
    private Dictionary<string, string> StartForm(string email, string firstName, string lastName) =>
        new(StringComparer.Ordinal)
        {
            ["client_id"] = options.NativeClient,
            ["challenge_type"] = NativeAuthenticationTransport.ChallengeTypes,
            ["username"] = email,
            ["attributes"] = JsonSerializer.Serialize(new RegistrationAttributes(
                firstName,
                lastName,
                $"{firstName} {lastName}")),
        };

    private Dictionary<string, string>? ChallengeForm(string? continuationToken) =>
        continuationToken is not { Length: > 0 } token
            ? null
            : new(StringComparer.Ordinal)
            {
                ["client_id"] = options.NativeClient,
                ["continuation_token"] = token,
                ["challenge_type"] = NativeAuthenticationTransport.ChallengeTypes,
            };

    private Dictionary<string, string>? CodeForm(string? continuationToken, string code) =>
        continuationToken is not { Length: > 0 } token
            ? null
            : new(StringComparer.Ordinal)
            {
                ["client_id"] = options.NativeClient,
                ["continuation_token"] = token,
                ["grant_type"] = "oob",
                ["oob"] = code,
            };

    private Dictionary<string, string>? PasswordForm(string? continuationToken, string password) =>
        continuationToken is not { Length: > 0 } token
            ? null
            : new(StringComparer.Ordinal)
            {
                ["client_id"] = options.NativeClient,
                ["continuation_token"] = token,
                ["grant_type"] = "password",
                ["password"] = password,
            };

    private Dictionary<string, string>? GrantForm(string? continuationToken, string password) =>
        continuationToken is not { Length: > 0 } token
            ? null
            : new(StringComparer.Ordinal)
            {
                ["client_id"] = options.NativeClient,
                ["continuation_token"] = token,
                ["grant_type"] = "continuation_token",
                ["password"] = password,
                ["scope"] = options.SessionScope,
            };
}
