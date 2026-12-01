using System.Net;
using FinoboPlatform.Core;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Results;
using FinoboPlatform.Infrastructure.Identity.Payloads;

namespace FinoboPlatform.Infrastructure.Identity;

/// <summary>The native-authentication password-reset flow. See <c>docs/api/shared/entra.md</c>.</summary>
internal sealed class EntraNativePasswordResetClient(
    NativeAuthenticationTransport transport,
    EntraOptions options,
    TimeProvider clock) : IIdentityPasswordReset
{
    private const string StartPath = "resetpassword/v1.0/start";

    private const string ChallengePath = "resetpassword/v1.0/challenge";

    private const string ContinuePath = "resetpassword/v1.0/continue";

    private const string SubmitPath = "resetpassword/v1.0/submit";

    private const string PollPath = "resetpassword/v1.0/poll_completion";

    /// <summary>The one poll status that means the password has been replaced.</summary>
    private const string SucceededStatus = "succeeded";

    /// <summary>The one poll status that means it will not be.</summary>
    private const string FailedStatus = "failed";

    private static readonly TimeSpan BetweenPolls = TimeSpan.FromSeconds(1);

    /// <inheritdoc/>
    public async Task<PasswordResetResult> StartAsync(string email, CancellationToken cancellationToken)
    {
        var started = await transport
            .PostAsync(StartPath, StartForm(email), cancellationToken);

        return started.IsSuccess
            ? await ChallengeAsync(
                    NativeAuthenticationTransport.ContinuationOf(started.Payload),
                    cancellationToken)
            : Refused(started);
    }

    /// <inheritdoc/>
    public async Task<PasswordResetResult> RedeemCodeAsync(
        string continuationToken,
        string code,
        CancellationToken cancellationToken)
    {
        var redeemed = await transport
            .PostAsync(ContinuePath, CodeForm(continuationToken, code), cancellationToken);

        return redeemed.IsSuccess ? Handed(redeemed) : Refused(redeemed);
    }

    /// <inheritdoc/>
    public async Task<PasswordResetResult> SubmitPasswordAsync(
        string continuationToken,
        string password,
        CancellationToken cancellationToken)
    {
        var submitted = await transport
            .PostAsync(SubmitPath, PasswordForm(continuationToken, password), cancellationToken);

        return submitted.IsSuccess
            ? await PollAsync(
                    NativeAuthenticationTransport.ContinuationOf(submitted.Payload),
                    cancellationToken)
            : Refused(submitted);
    }

    /// <summary>Asks the provider to mail the code, which the start alone does not.</summary>
    private async Task<PasswordResetResult> ChallengeAsync(
        string? continuationToken,
        CancellationToken cancellationToken)
    {
        var challenged = await transport
            .PostAsync(ChallengePath, ChallengeForm(continuationToken), cancellationToken);

        return challenged.IsSuccess ? Handed(challenged) : Refused(challenged);
    }

    /// <summary>Polls until the provider reports the reset applied, or the window closes.</summary>
    private async Task<PasswordResetResult> PollAsync(
        string? continuationToken,
        CancellationToken cancellationToken)
    {
        var deadline = clock.GetUtcNow() + Timeouts.EntraPasswordResetCompletion;
        var polled = await PollOnceAsync(continuationToken, cancellationToken);

        while (polled.Settled is null && clock.GetUtcNow() < deadline)
        {
            await Task.Delay(BetweenPolls, clock, cancellationToken);

            polled = await PollOnceAsync(polled.ContinuationToken, cancellationToken);
        }

        // Still working when the window closed: the outcome is unknown, so it escalates as no answer.
        return polled.Settled ?? new(polled.ContinuationToken, NativeAuthenticationTransport.Unreadable);
    }

    /// <summary>One poll: what it settles, and the handle the next one has to carry.</summary>
    private async Task<(PasswordResetResult? Settled, string? ContinuationToken)> PollOnceAsync(
        string? continuationToken,
        CancellationToken cancellationToken)
    {
        var polled = await transport
            .PostAsync(PollPath, PollForm(continuationToken), cancellationToken);

        // Follows a provider that rotates the handle between polls.
        return (
            Settled(polled),
            NativeAuthenticationTransport.ContinuationOf(polled.Payload) ?? continuationToken);
    }

    /// <summary>What one poll answer settles.</summary>
    /// <returns><see langword="null"/> where the provider is still working on the reset.</returns>
    private static PasswordResetResult? Settled(NativeAuthenticationAnswer polled) =>
        !polled.IsSuccess ? Refused(polled)
        : Says(polled.Payload, SucceededStatus) ? Handed(polled)
        : Says(polled.Payload, FailedStatus)
            ? new(NativeAuthenticationTransport.ContinuationOf(polled.Payload), Refusal(polled.Payload))
            : null;

    private static bool Says(NativeAuthenticationPayload payload, string status) =>
        string.Equals(payload.Status, status, StringComparison.Ordinal);

    // A `failed` poll can only be the password's fault, so the classifier must read it as a 400, not the 200.
    private static IdentityFailure Refusal(NativeAuthenticationPayload payload) =>
        new((int)HttpStatusCode.BadRequest, payload.Error);

    // A refused step still returns the handle a retry must carry.
    private static PasswordResetResult Refused(NativeAuthenticationAnswer answer) =>
        new(
            NativeAuthenticationTransport.ContinuationOf(answer.Payload),
            answer.Failure ?? NativeAuthenticationTransport.Unreadable);

    // A 2xx with no handle is no answer, not a refusal: the customer did nothing wrong.
    private static PasswordResetResult Handed(NativeAuthenticationAnswer answer) =>
        NativeAuthenticationTransport.ContinuationOf(answer.Payload) is { Length: > 0 } handle
            ? new(handle, Failure: null)
            : new(ContinuationToken: null, NativeAuthenticationTransport.Unreadable);

    private Dictionary<string, string> StartForm(string email) => new(StringComparer.Ordinal)
    {
        ["client_id"] = options.NativeClient,
        ["challenge_type"] = NativeAuthenticationTransport.ChallengeTypes,
        ["username"] = email,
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

    private Dictionary<string, string> CodeForm(string continuationToken, string code) =>
        new(StringComparer.Ordinal)
        {
            ["client_id"] = options.NativeClient,
            ["continuation_token"] = continuationToken,
            ["grant_type"] = "oob",
            ["oob"] = code,
        };

    private Dictionary<string, string> PasswordForm(string continuationToken, string password) =>
        new(StringComparer.Ordinal)
        {
            ["client_id"] = options.NativeClient,
            ["continuation_token"] = continuationToken,
            ["new_password"] = password,
        };

    private Dictionary<string, string>? PollForm(string? continuationToken) =>
        continuationToken is not { Length: > 0 } token
            ? null
            : new(StringComparer.Ordinal)
            {
                ["client_id"] = options.NativeClient,
                ["continuation_token"] = token,
            };
}
