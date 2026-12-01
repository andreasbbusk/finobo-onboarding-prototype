using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Results;
using FinoboPlatform.Core.Identity.Sessions;
using FinoboPlatform.Infrastructure.Identity.Payloads;

namespace FinoboPlatform.Infrastructure.Identity;

/// <summary>Customer sign-in and refresh over Entra native authentication. See <c>docs/api/shared/entra.md</c>.</summary>
// Hand-written: Microsoft ships no .NET native-authentication SDK.
internal sealed class EntraNativeAuthenticationClient(
    NativeAuthenticationTransport transport,
    EntraOptions options,
    TimeProvider clock) : IIdentityProvider
{
    private const string InitiatePath = "oauth2/v2.0/initiate";

    private const string ChallengePath = "oauth2/v2.0/challenge";

    private const string TokenPath = "oauth2/v2.0/token";

    /// <inheritdoc/>
    public async Task<IdentityResult<IdentitySession>> SignInWithPasswordAsync(
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        var granted = await SignInStepsAsync(email, password, cancellationToken);

        return granted.Failure is { } refused
            ? new(Value: null, Masked(refused))
            : Session(granted.Payload);
    }

    /// <inheritdoc/>
    public async Task<IdentityResult<IdentitySession>> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken)
    {
        var granted = await transport
            .PostAsync(TokenPath, RefreshForm(refreshToken), cancellationToken);

        return granted.Failure is { } refused
            ? new(Value: null, refused)
            : Session(granted.Payload);
    }

    private async Task<NativeAuthenticationAnswer> SignInStepsAsync(
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        var initiated = await transport
            .PostAsync(InitiatePath, InitiateForm(email), cancellationToken);
        if (!initiated.IsSuccess)
        {
            return initiated;
        }

        var challenged = await transport
            .PostAsync(ChallengePath, ChallengeForm(initiated.Payload), cancellationToken);

        return challenged.IsSuccess
            ? await transport
                .PostAsync(TokenPath, PasswordForm(challenged.Payload, password), cancellationToken)
            : challenged;
    }

    // Anti-enumeration: `initiate` answers user_not_found before any password is sent.
    // Only client errors are masked, so outages and rate limits still escalate.
    private static IdentityFailure Masked(IdentityFailure failure) =>
        IdentityFailureClassifier.IsClientError(failure)
            ? new IdentityFailure(failure.Status, IdentityErrorCodes.InvalidCredentials) { Cause = failure.Cause }
            : failure;

    private IdentityResult<IdentitySession> Session(NativeAuthenticationPayload? payload) =>
        NativeAuthenticationTransport.SessionOf(payload, clock);

    private Dictionary<string, string> InitiateForm(string email) => new(StringComparer.Ordinal)
    {
        ["client_id"] = options.NativeClient,
        ["challenge_type"] = NativeAuthenticationTransport.ChallengeTypes,
        ["username"] = email,
    };

    private Dictionary<string, string>? ChallengeForm(NativeAuthenticationPayload? initiated) =>
        NativeAuthenticationTransport.ContinuationOf(initiated) is not { } token
            ? null
            : new(StringComparer.Ordinal)
            {
                ["client_id"] = options.NativeClient,
                ["continuation_token"] = token,
                ["challenge_type"] = NativeAuthenticationTransport.ChallengeTypes,
            };

    private Dictionary<string, string>? PasswordForm(NativeAuthenticationPayload? challenged, string password) =>
        NativeAuthenticationTransport.ContinuationOf(challenged) is not { } token
            ? null
            : new(StringComparer.Ordinal)
            {
                ["client_id"] = options.NativeClient,
                ["continuation_token"] = token,
                ["grant_type"] = "password",
                ["password"] = password,
                ["scope"] = options.SessionScope,
            };

    private Dictionary<string, string> RefreshForm(string refreshToken) => new(StringComparer.Ordinal)
    {
        ["client_id"] = options.NativeClient,
        ["grant_type"] = "refresh_token",
        ["refresh_token"] = refreshToken,
        ["scope"] = options.SessionScope,
    };
}
