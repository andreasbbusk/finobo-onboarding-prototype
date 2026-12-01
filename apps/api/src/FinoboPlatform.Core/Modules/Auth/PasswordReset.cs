using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Callers;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Results;
using FinoboPlatform.Core.Identity.Sessions;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>A password reset held open between mailing the code and redeeming it. See <c>docs/api/modules/auth-password-reset.md</c>.</summary>
public sealed class PasswordReset(
    IPasswordResetFlowRepository flows,
    IIdentityPasswordReset resets,
    IIdentityProvider identity,
    IIdentityAdministration accounts,
    IPersonAccountLookup people,
    IRevocationFloorWriter floors,
    TimeProvider clock,
    ILogger<PasswordReset> logger)
{
    /// <summary>Opens a reset for <paramref name="address"/> and asks the provider to mail its code.</summary>
    /// <returns>The flow's opaque id; an unknown address gets an id that opens nothing, so the two look alike.</returns>
    /// <exception cref="BadGatewayException">The provider did not answer, propagated by the classifier.</exception>
    /// <exception cref="TooManyRequestsException">The provider was rate-limited, propagated by the classifier.</exception>
    public async Task<Guid> StartAsync(string address, CancellationToken cancellationToken)
    {
        var person = await people.FindByAddressAsync(address, cancellationToken);
        if (person is null)
        {
            return Unopened();
        }

        var opened = await resets.StartAsync(address, cancellationToken);
        if (!opened.IsSuccess)
        {
            // Every client-side refusal is swallowed: an answer that varied with the reason
            // would disclose whether the provider knows the address.
            IdentityFailureClassifier.ThrowUnlessClientError(
                logger,
                opened.Failure,
                IdentityOperation.StartPasswordReset);

            return Unopened();
        }

        return await OpenAsync(person.PersonId, address, opened.ContinuationToken, cancellationToken);
    }

    /// <summary>Redeems the code, replaces the password, and signs the caller in on the new one.</summary>
    /// <returns>Who the account is, and the session the sign-in issued.</returns>
    /// <exception cref="BadRequestException">Unknown flow, expired, spent, a wrong code, or an address that no longer names the flow's person — one answer for all five.</exception>
    /// <exception cref="InternalErrorException">The revoke or the floor write was refused.</exception>
    /// <exception cref="UnauthorizedException">The sessions are gone and either the password or the session could not follow.</exception>
    /// <exception cref="BadGatewayException">A provider call did not answer, propagated by the classifier.</exception>
    public async Task<Authentication> ConfirmAsync(
        Guid flowId,
        string code,
        string password,
        CancellationToken cancellationToken)
    {
        var flow = await ChargeFlowAsync(flowId, cancellationToken);
        var (accountId, proved) = await RedeemChargedAsync(flow, code, cancellationToken);

        // After the code, or anyone knowing an address could sign every device out; before the
        // password, or the provider refuses the sign-in below for minutes.
        await RevokeAsync(accountId, cancellationToken);
        await WriteAsync(proved, password, cancellationToken);

        // Before the sign-in, or the floor would refuse the new session.
        await floors
            .RaiseFloorAsync(accountId, RevocationFloor.From(clock.GetUtcNow()), cancellationToken);

        return await ReauthenticateAsync(flow.Address, password, cancellationToken);
    }

    /// <summary>Writes the flow the provider just opened.</summary>
    private async Task<Guid> OpenAsync(
        Guid personId,
        string address,
        string? continuationToken,
        CancellationToken cancellationToken)
    {
        if (continuationToken is not { Length: > 0 } handle)
        {
            return Unopened();
        }

        var flow = new PendingPasswordReset(
            Guid.NewGuid(),
            personId,
            address,
            handle,
            Attempts: 0,
            clock.GetUtcNow() + PasswordResetPolicy.FlowTtl);

        return await flows.StartAsync(flow, cancellationToken)
            ? flow.Id
            : Unopened();
    }

    /// <summary>The flow, charged one attempt, if it is one this platform is still willing to accept a code for.</summary>
    /// <exception cref="BadRequestException">Unknown, expired, or out of attempts.</exception>
    // Charged before the provider sees the code, so the cap holds for guesses in flight together.
    private async Task<PendingPasswordReset> ChargeFlowAsync(Guid flowId, CancellationToken cancellationToken) =>
        await flows.ChargeAsync(flowId, clock.GetUtcNow(), PasswordResetPolicy.MaxAttempts, cancellationToken)
        ?? throw Refused();

    /// <summary>The account the address is registered on, which has to be the flow's own person.</summary>
    /// <exception cref="BadRequestException">The address no longer names the flow's person.</exception>
    // Read again rather than stored: the revoke must land on the account the address names now.
    private async Task<Guid> AccountAsync(PendingPasswordReset flow, CancellationToken cancellationToken)
    {
        var person = await people.FindByAddressAsync(flow.Address, cancellationToken);

        return person is { } registered && registered.PersonId == flow.PersonId
            ? registered.AccountId
            : throw Refused();
    }

    /// <summary>Redeems the code on the charged flow and spends it.</summary>
    /// <returns>The account the address names, and the handle the write has to carry.</returns>
    /// <exception cref="BadRequestException">The code was refused, or the address no longer names the flow's person.</exception>
    // Only a code the provider refused keeps its charge; every other failure is refunded.
    private async Task<(Guid AccountId, string Handle)> RedeemChargedAsync(
        PendingPasswordReset flow,
        string code,
        CancellationToken cancellationToken)
    {
        var codeRefused = false;

        try
        {
            var accountId = await AccountAsync(flow, cancellationToken);
            var proved = await resets
                .RedeemCodeAsync(flow.ContinuationToken, code, cancellationToken);

            codeRefused = !proved.IsSuccess && IdentityFailureClassifier.IsClientError(proved.Failure);
            var handle = await HandleOfAsync(flow, proved, cancellationToken);

            // Spent here: a retry would present a pre-code handle the provider may no longer accept.
            await flows.ConsumeAsync(flow.Id, cancellationToken);

            return (accountId, handle);
        }
        catch when (!codeRefused)
        {
            await AttemptRefund.RefundAsync(token => flows.RefundAsync(flow.Id, token), logger);
            throw;
        }
    }

    /// <summary>The handle the write has to carry, once the provider has accepted the code.</summary>
    /// <exception cref="BadRequestException">The provider refused the code.</exception>
    private async Task<string> HandleOfAsync(
        PendingPasswordReset flow,
        PasswordResetResult proved,
        CancellationToken cancellationToken)
    {
        if (!proved.IsSuccess)
        {
            // A refused step rotates the handle too, so the next guess must present the new one.
            await CarryForwardAsync(flow.Id, proved, cancellationToken);

            IdentityFailureClassifier.ThrowUnlessClientError(
                logger,
                proved.Failure,
                IdentityOperation.RedeemPasswordResetCode);

            throw Refused();
        }

        return proved.ContinuationToken is { Length: > 0 } handle ? handle : throw Refused();
    }

    /// <summary>Writes the new password and waits for the provider to report it applied.</summary>
    /// <exception cref="UnauthorizedException">The sessions are gone and the password did not change.</exception>
    private async Task WriteAsync(string handle, string password, CancellationToken cancellationToken)
    {
        var written = await resets
            .SubmitPasswordAsync(handle, password, cancellationToken);

        if (!written.IsSuccess)
        {
            IdentityFailureClassifier.ThrowUnlessClientError(
                logger,
                written.Failure,
                IdentityOperation.SubmitPasswordReset);

            // The banned-password list is unpublished, so the contract cannot catch this first.
            throw new UnauthorizedException(
                AuthModuleMessages.SessionsEndedPasswordUnchanged,
                new PasswordChangeOutcome(PasswordChanged: false));
        }
    }

    /// <exception cref="InternalErrorException">Every device stayed signed in and nothing changed.</exception>
    private async Task RevokeAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var result = await accounts.RevokeSessionsAsync(accountId, cancellationToken);

        if (result.Failure is { } failure)
        {
            IdentityFailureClassifier.ThrowUnlessClientError(logger, failure, IdentityOperation.RevokeSessions);

            throw new InternalErrorException(AuthModuleMessages.UpdatePasswordFailed);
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

    /// <summary>Stores the handle a refused answer carried, so the next guess presents that one.</summary>
    private Task CarryForwardAsync(Guid flowId, PasswordResetResult answer, CancellationToken cancellationToken) =>
        answer.ContinuationToken is { Length: > 0 } token
            ? flows.CarryForwardAsync(flowId, token, cancellationToken)
            : Task.CompletedTask;

    private static Authentication Granted(IdentitySession session) =>
        new(
            new AuthenticatedUser(session.AccountId, session.Username),
            new IssuedSession(session.AccessToken, session.RefreshToken, session.ExpiresAt));

    /// <summary>The id a start that opened nothing answers with, indistinguishable from one that did.</summary>
    private static Guid Unopened() => Guid.NewGuid();

    private static BadRequestException Refused() =>
        new(AuthModuleMessages.InvalidPasswordResetCode);
}
