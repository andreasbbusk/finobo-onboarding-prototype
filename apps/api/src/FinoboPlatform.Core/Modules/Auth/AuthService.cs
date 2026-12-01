using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Callers;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Results;
using FinoboPlatform.Core.Identity.Sessions;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>The auth module's sign-in, refresh and sign-out of all devices. See <c>docs/api/modules/auth.md</c>.</summary>
public sealed class AuthService(
    IIdentityProvider identity,
    IIdentityAdministration accounts,
    IPersonProvisioner people,
    IRevocationFloorWriter floors,
    PlusAddressPolicy plusAddresses,
    IAnalyticsClient analytics,
    TimeProvider clock,
    ILogger<AuthService> logger)
{
    private const string PasswordMethod = "password";

    /// <summary>Exchanges an email and password for a session.</summary>
    /// <exception cref="UnauthorizedException">The provider refused the credentials.</exception>
    /// <exception cref="BadRequestException">The account's address is a plus address the policy refuses.</exception>
    public async Task<Authentication> LogInAsync(
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        var result = await identity.SignInWithPasswordAsync(email, password, cancellationToken);

        // One answer for every refusal, so the endpoint is no account-existence oracle.
        var granted = Established(result, IdentityOperation.SignIn)
            ?? throw new UnauthorizedException(AuthModuleMessages.InvalidCredentials);

        // Before provisioning, since the tenant's own sign-up can create an account without this API.
        // The token's address is the one provisioned; without one, the address signed in with names the account.
        plusAddresses.ThrowIfRefused(granted.User.Email ?? email);

        await ProvisionAsync(granted, cancellationToken);
        analytics.Capture(DistinctId(granted), AnalyticsEvent.AuthLoggedIn, Properties("method", PasswordMethod));

        return granted;
    }

    /// <summary>Exchanges a refresh token for a fresh session.</summary>
    /// <exception cref="UnauthorizedException">The provider would not exchange it.</exception>
    public async Task<Authentication> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var result = await identity.RefreshAsync(refreshToken, cancellationToken);

        return Established(result, IdentityOperation.Refresh)
            ?? throw new UnauthorizedException(AuthModuleMessages.InvalidSession);
    }

    /// <summary>Revokes every session of the account and raises its revocation floor (D67, D153, D178).</summary>
    /// <exception cref="InternalErrorException">The provider would not revoke them.</exception>
    public async Task SignOutAllAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var result = await accounts.RevokeSessionsAsync(accountId, cancellationToken);

        if (result.Failure is { } failure)
        {
            IdentityFailureClassifier.ThrowUnlessClientError(logger, failure, IdentityOperation.RevokeSessions);

            throw new InternalErrorException(AuthModuleMessages.SignOutAllFailed);
        }

        // After the revoke, so no refresh can mint a token between the two that the floor
        // would then accept for the rest of its lifetime.
        await floors
            .RaiseFloorAsync(accountId, RevocationFloor.From(clock.GetUtcNow()), cancellationToken);
    }

    // Not called on refresh: its subject already passed through one of these, and refresh
    // runs on every navigation.
    /// <summary>Ensures the account behind a new session has its person row.</summary>
    private Task<Guid> ProvisionAsync(Authentication granted, CancellationToken cancellationToken) =>
        people.ProvisionAsync(
            new ProvisionedIdentity(granted.User.Id, new PersonContact(granted.User.Email, Phone: null)),
            cancellationToken);

    /// <summary>The session a provider call produced, after escalating non-client failures.</summary>
    /// <returns><see langword="null"/> where the provider refused the caller.</returns>
    /// <exception cref="BadGatewayException">The provider answered 5xx or did not answer.</exception>
    /// <exception cref="TooManyRequestsException">The provider answered 429.</exception>
    private Authentication? Established(IdentityResult<IdentitySession> result, IdentityOperation operation)
    {
        if (result.Failure is { } failure)
        {
            IdentityFailureClassifier.ThrowUnlessClientError(logger, failure, operation);

            return null;
        }

        var session = result.Value!;

        return new Authentication(
            new AuthenticatedUser(session.AccountId, session.Username),
            new IssuedSession(session.AccessToken, session.RefreshToken, session.ExpiresAt));
    }

    // The account's own id, which apps/web's client-side SDK also identifies with, so
    // the two halves of each funnel land on one person rather than two.
    private static string DistinctId(Authentication authentication) =>
        authentication.User.Id.ToString();

    private static Dictionary<string, object> Properties(string name, object value) =>
        new(StringComparer.Ordinal) { [name] = value };
}
