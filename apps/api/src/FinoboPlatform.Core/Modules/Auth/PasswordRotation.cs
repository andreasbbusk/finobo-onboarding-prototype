using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Callers;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Sessions;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>Changes a password and re-signs the caller in. See <c>docs/api/modules/auth-password-change.md</c>.</summary>
public sealed class PasswordRotation(
    IIdentityProvider identity,
    IIdentityAdministration accounts,
    IRevocationFloorWriter floors,
    IPersonContactLookup people,
    TimeProvider clock,
    ILogger<PasswordRotation> logger)
{
    /// <summary>Replaces the account's password and hands the caller a fresh session.</summary>
    /// <returns>The new session; the presented one is revoked.</returns>
    /// <exception cref="NotFoundException">The account has no email to sign back in with.</exception>
    /// <exception cref="InternalErrorException">The revoke was refused.</exception>
    /// <exception cref="UnauthorizedException">No replacement session could be issued.</exception>
    /// <exception cref="BadGatewayException">The tenant did not answer.</exception>
    /// <exception cref="TooManyRequestsException">The tenant rate-limited the call.</exception>
    public async Task<Authentication> RotateAsync(
        Guid accountId,
        string password,
        CancellationToken cancellationToken)
    {
        // Read first, so a refusal leaves the old password working.
        var address = await AddressAsync(accountId, cancellationToken);

        // Revoke before write: write-then-revoke makes Entra refuse the new password
        // (AADSTS50126) for up to five minutes.
        await RevokeAsync(accountId, cancellationToken);
        await WriteAsync(accountId, password, cancellationToken);

        // Raised before the sign-in, or the floor would refuse the new session too.
        await floors
            .RaiseFloorAsync(accountId, RevocationFloor.From(clock.GetUtcNow()), cancellationToken);

        return await ReauthenticateAsync(address, password, cancellationToken);
    }

    /// <exception cref="NotFoundException">No person row, or none carrying an address.</exception>
    private async Task<string> AddressAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var contact = await people.FindContactAsync(accountId, cancellationToken);

        return contact?.Email is { Length: > 0 } address
            ? address
            : throw new NotFoundException(AuthModuleMessages.NoEmailToReauthenticate);
    }

    /// <exception cref="InternalErrorException">Every device stayed signed in and nothing changed.</exception>
    private async Task RevokeAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var result = await accounts.RevokeSessionsAsync(accountId, cancellationToken);

        if (result.Failure is { } failure)
        {
            IdentityFailureClassifier.ThrowUnlessClientError(logger, failure, IdentityOperation.RevokeSessions);

            // Nothing is written yet, so the old password still works.
            throw new InternalErrorException(AuthModuleMessages.UpdatePasswordFailed);
        }
    }

    /// <exception cref="UnauthorizedException">The sessions are gone and the password did not change.</exception>
    private async Task WriteAsync(Guid accountId, string password, CancellationToken cancellationToken)
    {
        var result = await accounts.SetPasswordAsync(accountId, password, cancellationToken);

        if (result.Failure is { } failure)
        {
            IdentityFailureClassifier.ThrowUnlessClientError(logger, failure, IdentityOperation.SetPassword);

            // Sessions are already revoked; the old password still signs in.
            throw new UnauthorizedException(
                AuthModuleMessages.SessionsEndedPasswordUnchanged,
                new PasswordChangeOutcome(PasswordChanged: false));
        }
    }

    /// <exception cref="UnauthorizedException">The new password would not sign the caller in.</exception>
    private async Task<Authentication> ReauthenticateAsync(
        string address,
        string password,
        CancellationToken cancellationToken)
    {
        var result = await identity
            .SignInWithPasswordAsync(address, password, cancellationToken);

        if (result.Failure is { } failure)
        {
            IdentityFailureClassifier.ThrowUnlessClientError(logger, failure, IdentityOperation.SignIn);

            throw new UnauthorizedException(
                AuthModuleMessages.PasswordChangedWithoutSession,
                new PasswordChangeOutcome(PasswordChanged: true));
        }

        return Granted(result.Value!);
    }

    private static Authentication Granted(IdentitySession session) =>
        new(
            new AuthenticatedUser(session.AccountId, session.Username),
            new IssuedSession(session.AccessToken, session.RefreshToken, session.ExpiresAt));
}
