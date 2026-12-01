using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Callers;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Results;
using FinoboPlatform.Core.Identity.Sessions;
using FinoboPlatform.Core.Invites.Interfaces;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>The sign-up flow, held open between mailing the code and redeeming it. See <c>docs/api/modules/auth-registration.md</c>.</summary>
public sealed partial class Registration(
    ISignUpFlowRepository flows,
    IIdentityRegistration registrations,
    IIdentityAdministration accounts,
    IPersonProvisioner people,
    IHouseholdService household,
    PlusAddressPolicy plusAddresses,
    IInviteeRepository invitees,
    IAnalyticsClient analytics,
    IIssueReporter issues,
    TimeProvider clock,
    ILogger<Registration> logger)
{
    /// <summary>The household write, then one retry. The signup still opens if both are refused.</summary>
    private const int HouseholdAttempts = 2;

    /// <summary>What the resend acts on, since one endpoint serves every registration.</summary>
    private static readonly SignUpFlowKind[] AnyKind =
        [SignUpFlowKind.SignUp, SignUpFlowKind.InviteSignUp, SignUpFlowKind.OnboardingSignUp];

    private static readonly SignUpFlowKind[] PlainConfirmKinds =
        [SignUpFlowKind.SignUp, SignUpFlowKind.InviteSignUp];

    /// <summary>Creates the person row a brand-new customer needs, provisions their household, then opens their registration.</summary>
    /// <returns>The flow's opaque id, which the confirm step presents with the code.</returns>
    /// <exception cref="ConflictException">The address already has an account.</exception>
    /// <exception cref="BadRequestException">A plus address the policy refuses, or any other refusal by the provider.</exception>
    /// <exception cref="BadGatewayException">The provider did not answer, propagated by the classifier.</exception>
    public async Task<Guid> SignUpAsync(RegistrationContact contact, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contact);

        plusAddresses.ThrowIfRefused(contact.Email);

        // Kept whatever the provider says: it is a lead even without an account (D141, D143).
        var personId = await people
            .CreateAsync(
                new UnclaimedPerson(new PersonContact(contact.Email, Phone: null), contact.FirstName, contact.LastName),
                cancellationToken);

        // Only plain signup. Onboarding creates the household itself, and an invite already has one.
        await ProvisionHouseholdAsync(personId, cancellationToken);

        return await StartAsync(personId, contact, SignUpFlowKind.SignUp, cancellationToken);
    }

    /// <summary>Opens the funnel's registration for a person that already exists and has no login.</summary>
    /// <returns>The flow's opaque id, which <c>POST /onboarding/confirm-account</c> presents with the code.</returns>
    /// <exception cref="ConflictException">The address already has an account.</exception>
    /// <exception cref="BadRequestException">The provider refused the registration for any other reason.</exception>
    /// <exception cref="NotFoundException">The person row went away before the flow could be written.</exception>
    /// <exception cref="BadGatewayException">The provider did not answer, propagated by the classifier.</exception>
    public Task<Guid> StartForOnboardingAsync(
        Guid personId,
        RegistrationContact contact,
        CancellationToken cancellationToken) =>
        StartAsync(personId, contact, SignUpFlowKind.OnboardingSignUp, cancellationToken);

    /// <summary>Opens an invite sign-up on the invited person and saves the last name with the flow. Confirm is <c>POST /auth/signup/confirm</c>.</summary>
    public async Task<Guid> StartForInviteeAsync(
        Guid personId,
        RegistrationContact contact,
        CancellationToken cancellationToken)
    {
        var flow = await OpenAsync(personId, contact, SignUpFlowKind.InviteSignUp, cancellationToken);

        return Stored(flow, await flows.StartWithLastNameAsync(flow, contact.LastName, cancellationToken));
    }

    /// <summary>Asks the provider to mail the pending code again, for any registration.</summary>
    /// <exception cref="BadRequestException">Unknown flow, expired, or out of attempts — one answer for all three.</exception>
    /// <exception cref="BadGatewayException">The provider did not answer, propagated by the classifier.</exception>
    public async Task ResendCodeAsync(Guid flowId, CancellationToken cancellationToken)
    {
        var flow = await OpenFlowAsync(flowId, AnyKind, cancellationToken);

        var challenged = await registrations
            .ResendCodeAsync(flow.ContinuationToken, cancellationToken);

        await CarryForwardAsync(flow.Id, challenged, cancellationToken);

        Opened(challenged, IdentityOperation.ResendRegistrationCode);
    }

    /// <summary>Redeems a plain or invite sign-up's code, then names the account, as nothing after the attach can roll it back.</summary>
    /// <returns>Who the account is, the session it was issued, and the person it now owns.</returns>
    /// <exception cref="BadRequestException">Unknown flow, a funnel flow, expired, spent, or a wrong code — one answer for all five.</exception>
    /// <exception cref="InternalErrorException">The provider finished but issued no readable session.</exception>
    /// <exception cref="BadGatewayException">The provider did not answer, propagated by the classifier.</exception>
    public async Task<ConfirmedRegistration> ConfirmAsync(
        Guid flowId,
        string code,
        CancellationToken cancellationToken)
    {
        var confirmed = await ConfirmAsync(flowId, code, PlainConfirmKinds, cancellationToken);

        await NameAsync(confirmed);

        return confirmed;
    }

    /// <summary>Redeems the funnel's code without naming the account, which the funnel's completion can still roll back; call <see cref="NameAsync"/> after it.</summary>
    /// <returns>Who the account is, the session it was issued, and the person it now owns.</returns>
    /// <exception cref="BadRequestException">Unknown flow, a plain or invite sign-up's flow, expired, spent, or a wrong code — one answer for all five.</exception>
    /// <exception cref="InternalErrorException">The provider finished but issued no readable session.</exception>
    /// <exception cref="BadGatewayException">The provider did not answer, propagated by the classifier.</exception>
    public Task<ConfirmedRegistration> ConfirmForOnboardingAsync(
        Guid flowId,
        string code,
        CancellationToken cancellationToken) =>
        ConfirmAsync(flowId, code, [SignUpFlowKind.OnboardingSignUp], cancellationToken);

    /// <summary>Provisions the household. A refusal is tried once more, and the signup still opens if that fails too.</summary>
    private async Task ProvisionHouseholdAsync(Guid personId, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= HouseholdAttempts; attempt++)
        {
            try
            {
                await household.CreateHouseholdAsync(personId, adults: 1, children: 0, HouseholdEconomy.None, cancellationToken);
                return;
            }
            catch (InternalErrorException failure)
            {
                // The customer still receives the code. The write is idempotent, so the retry cannot duplicate it.
                if (attempt < HouseholdAttempts)
                {
                    continue;
                }

                LogHouseholdFailed(personId, failure);
                issues.CaptureError(
                    AuthModuleMessages.HouseholdFailed,
                    new Dictionary<string, object?>(StringComparer.Ordinal) { ["personId"] = personId });
            }
        }
    }

    /// <summary>Opens a registration for a person that already exists and has no login.</summary>
    /// <returns>The flow's opaque id, which the confirm step presents with the code.</returns>
    private async Task<Guid> StartAsync(
        Guid personId,
        RegistrationContact contact,
        SignUpFlowKind kind,
        CancellationToken cancellationToken)
    {
        var flow = await OpenAsync(personId, contact, kind, cancellationToken);

        return Stored(flow, await flows.StartAsync(flow, cancellationToken));
    }

    /// <summary>Starts the registration with the provider; the flow is not stored yet.</summary>
    private async Task<PendingSignUp> OpenAsync(
        Guid personId,
        RegistrationContact contact,
        SignUpFlowKind kind,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contact);

        var opened = await registrations
            .StartAsync(contact.Email, contact.FirstName, contact.LastName, cancellationToken);

        var token = Opened(opened, IdentityOperation.StartRegistration);
        return new PendingSignUp(
            Guid.NewGuid(),
            kind,
            personId,
            contact.Email,
            token,
            Attempts: 0,
            clock.GetUtcNow() + SignUpPolicy.FlowTtl);
    }

    /// <summary>The flow's id once stored.</summary>
    /// <exception cref="NotFoundException">The person row went away before the flow could be written.</exception>
    private static Guid Stored(PendingSignUp flow, bool stored) =>
        stored ? flow.Id : throw new NotFoundException(AuthModuleMessages.NoPersonToRegister);

    private async Task<ConfirmedRegistration> ConfirmAsync(
        Guid flowId,
        string code,
        IReadOnlyCollection<SignUpFlowKind> kinds,
        CancellationToken cancellationToken)
    {
        // Charged before the provider sees the code, so the cap holds for guesses in flight together.
        var flow = await flows.ChargeAsync(
                flowId,
                kinds,
                clock.GetUtcNow(),
                SignUpPolicy.MaxAttempts,
                cancellationToken)
            ?? throw Refused();

        var session = await RedeemChargedAsync(flow, code, cancellationToken);

        // The id apps/web's SDK identifies with, so both halves of the funnel land on one person.
        analytics.Capture(session.AccountId.ToString(), AnalyticsEvent.AuthSignedUp);

        return new ConfirmedRegistration(flow.PersonId, Granted(session), flow.Name);
    }

    /// <summary>Presents the code on the charged flow and attaches the account it creates.</summary>
    /// <returns>The session the finished registration issued.</returns>
    // Only a code the provider refused keeps its charge; an outage reports CodeRefused too.
    private async Task<IdentitySession> RedeemChargedAsync(
        PendingSignUp flow,
        string code,
        CancellationToken cancellationToken)
    {
        var codeRefused = false;

        try
        {
            var granted = await registrations
                .CompleteAsync(flow.ContinuationToken, code, HiddenPassword.Generate(), cancellationToken);

            codeRefused = granted is { CodeRefused: true, Failure: { } failure }
                && IdentityFailureClassifier.IsClientError(failure);
            await CarryForwardAsync(flow.Id, granted, cancellationToken);

            var session = granted.Session ?? await RefuseSessionlessAsync(flow, granted);
            await AttachAsync(flow, session, cancellationToken);

            return session;
        }
        catch when (!codeRefused)
        {
            await AttemptRefund.RefundAsync(token => flows.RefundAsync(flow.Id, token), logger);
            throw;
        }
    }

    /// <summary>Answers a completion that issued no session, abandoning an account it may have left.</summary>
    /// <returns>Never; it always throws.</returns>
    /// <exception cref="BadRequestException">The provider refused a step.</exception>
    /// <exception cref="InternalErrorException">The provider finished but issued no readable session.</exception>
    private async Task<IdentitySession> RefuseSessionlessAsync(PendingSignUp flow, RegistrationResult granted)
    {
        // The password is set before the grant names the account, so a refusal past the
        // code step can leave an account this platform holds no id for.
        if (!granted.CodeRefused)
        {
            await AbandonAsync(flow);
        }

        Refuse(granted);

        throw new InternalErrorException(AuthModuleMessages.SignUpIssuedNoSession);
    }

    /// <summary>Never throws: a working account is not rolled back over its display name, so a failure is reported instead.</summary>
    public async Task NameAsync(ConfirmedRegistration confirmed)
    {
        ArgumentNullException.ThrowIfNull(confirmed);

        // Both registrations require the names, so a row without them is left as the provider made it.
        if (confirmed.Name is not { } name)
        {
            return;
        }

        var accountId = confirmed.Granted.User.Id;

        try
        {
            // Not the request's token: the account exists whether or not the caller is still waiting.
            using var budget = new CancellationTokenSource(Timeouts.EntraAccountNaming, clock);
            var named = await accounts.SetNameAsync(accountId, name, budget.Token);

            if (named.Failure is { } failure)
            {
                LogNamingRefused(accountId, failure.Status, failure.Code, failure.Cause);
                ReportNamingFailed(accountId, failure.Cause);
            }
        }
        catch (Exception failure)
        {
            // Swallowed: refusals arrive as results, and the account already works without its name.
            LogNamingFailed(accountId, failure);
            ReportNamingFailed(accountId, failure);
        }
    }

    /// <summary>Deletes the account of a failed registration, keeping the person row (D143). Never throws.</summary>
    public async Task RollBackAsync(Guid accountId)
    {
        await DetachAsync(accountId);
        await DeleteAsync(accountId);
    }

    /// <summary>Deletes, by address, an account a failed confirm may have left, and spends the flow. Never throws.</summary>
    private async Task AbandonAsync(PendingSignUp flow)
    {
        var found = await accounts.FindAccountAsync(flow.Address, CancellationToken.None);

        if (found.AccountId is { } accountId)
        {
            await DeleteAsync(accountId);
        }
        else if (!found.IsSuccess)
        {
            LogAbandonLookupFailed(found.Failure.Status, found.Failure.Code);
            issues.CaptureError(AuthModuleMessages.AbandonLookupFailed);
        }

        await SpendAsync(flow.Id);
    }

    /// <summary>Deletes the account a failed registration created, reporting a refusal.</summary>
    private async Task DeleteAsync(Guid accountId)
    {
        // Not the request's token: it is often already cancelled, which would orphan the account.
        var deleted = await accounts.DeleteAccountAsync(accountId, CancellationToken.None);

        if (deleted.Failure is { } failure)
        {
            LogRollbackFailed(accountId, failure.Status, failure.Code);
            issues.CaptureError(
                AuthModuleMessages.RollbackFailed,
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["accountId"] = accountId });
        }
    }

    /// <summary>Carries the exception type, so a timeout and an unreachable host read differently.</summary>
    private void ReportNamingFailed(Guid accountId, Exception? cause)
    {
        var context = new Dictionary<string, object?>(StringComparer.Ordinal) { ["accountId"] = accountId };

        if (cause is not null)
        {
            context["cause"] = cause.GetType().FullName;
        }

        issues.CaptureError(AuthModuleMessages.NamingFailed, context);
    }

    /// <summary>Spends the flow of an abandoned registration, reporting a refusal.</summary>
    private async Task SpendAsync(Guid flowId)
    {
        try
        {
            await flows.ConsumeAsync(flowId, CancellationToken.None);
        }
        catch (Exception failure)
        {
            // Swallowed: the original failure is the one to report, and an open flow expires.
            LogAbandonFailed(flowId, failure);
            issues.CaptureError(AuthModuleMessages.AbandonFailed);
        }
    }

    /// <summary>Links the new account to the flow's person and spends the flow.</summary>
    // The account already exists, so a failure here must delete it; the person row stays (D143).
    private async Task AttachAsync(
        PendingSignUp flow,
        IdentitySession session,
        CancellationToken cancellationToken)
    {
        try
        {
            await RefuseDeadInviteAsync(flow, cancellationToken);
            await people.LinkAsync(flow.PersonId, session.AccountId, flow.Address, cancellationToken);
            await flows.ConsumeAsync(flow.Id, cancellationToken);
        }
        catch (ConflictException)
        {
            // The row was linked or readdressed after the flow was read: the same answer as a wrong code.
            await RollBackAsync(session.AccountId);
            throw Refused();
        }
        catch
        {
            await RollBackAsync(session.AccountId);
            throw;
        }
    }

    /// <summary>An invite sign-up stops when its invite is no longer live. No other kind consults invites.</summary>
    /// <exception cref="BadRequestException">The same answer as a wrong code, so confirm does not say the invite died.</exception>
    private async Task RefuseDeadInviteAsync(PendingSignUp flow, CancellationToken cancellationToken)
    {
        if (flow.Kind != SignUpFlowKind.InviteSignUp)
        {
            return;
        }

        if (!await invitees.MayLinkSignupAsync(flow.PersonId, cancellationToken))
        {
            throw Refused();
        }
    }

    private static Authentication Granted(IdentitySession session) =>
        new(
            new AuthenticatedUser(session.AccountId, session.Username),
            new IssuedSession(session.AccessToken, session.RefreshToken, session.ExpiresAt));

    /// <summary>The flow, if it is one this platform is still willing to present a code for.</summary>
    /// <exception cref="BadRequestException">Unknown, of another kind, expired, or out of attempts.</exception>
    private async Task<PendingSignUp> OpenFlowAsync(
        Guid flowId,
        IReadOnlyCollection<SignUpFlowKind> kinds,
        CancellationToken cancellationToken)
    {
        var flow = await flows.FindAsync(flowId, kinds, cancellationToken);

        return flow is null || Spent(flow) ? throw Refused() : flow;
    }

    /// <summary>Whether the flow is past its expiry or out of attempts.</summary>
    private bool Spent(PendingSignUp flow) =>
        clock.GetUtcNow() >= flow.ExpiresAt || flow.Attempts >= SignUpPolicy.MaxAttempts;

    /// <summary>Stores the handle the provider's answer carried, so the next call presents that one.</summary>
    private Task CarryForwardAsync(Guid flowId, RegistrationResult answer, CancellationToken cancellationToken) =>
        answer.ContinuationToken is { Length: > 0 } token
            ? flows.CarryForwardAsync(flowId, token, cancellationToken)
            : Task.CompletedTask;

    /// <summary>Answers the one refusal; the attempt was charged before the code was presented.</summary>
    /// <exception cref="BadRequestException">The provider refused the step that presents the code.</exception>
    /// <exception cref="BadGatewayException">The provider did not answer, propagated by the classifier.</exception>
    private void Refuse(RegistrationResult granted)
    {
        if (granted.Failure is not { } failure)
        {
            return;
        }

        IdentityFailureClassifier.ThrowUnlessClientError(logger, failure, IdentityOperation.CompleteRegistration);

        throw Refused();
    }

    /// <summary>The handle a start or a resend opened the flow with.</summary>
    /// <exception cref="ConflictException">The address already has an account.</exception>
    /// <exception cref="BadRequestException">Any other client-side refusal, and a 2xx with no handle.</exception>
    /// <exception cref="BadGatewayException">The provider did not answer, propagated by the classifier.</exception>
    private string Opened(RegistrationResult opened, IdentityOperation operation)
    {
        if (opened.Failure is { } failure)
        {
            IdentityFailureClassifier.ThrowUnlessClientError(logger, failure, operation);

            // Sign-up discloses existence by design: it is the question the call asks.
            throw failure.Code == IdentityErrorCodes.UserAlreadyExists
                ? new ConflictException(AuthModuleMessages.AccountAlreadyExists)
                : new BadRequestException(AuthModuleMessages.SignUpFailed);
        }

        return opened.ContinuationToken is { Length: > 0 } token
            ? token
            : throw new BadRequestException(AuthModuleMessages.SignUpFailed);
    }

    /// <summary>Detaches the person row from the account about to be deleted, keeping the row.</summary>
    private async Task DetachAsync(Guid accountId)
    {
        try
        {
            await people.UnlinkAsync(accountId, CancellationToken.None);
        }
        catch (Exception failure)
        {
            // Swallowed: the original failure is the one to report, and the account is still deleted.
            LogDetachFailed(accountId, failure);
            issues.CaptureError(
                AuthModuleMessages.DetachFailed,
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["accountId"] = accountId });
        }
    }

    private static BadRequestException Refused() =>
        new(AuthModuleMessages.InvalidSignUpCode);

    [LoggerMessage(
        EventId = 49,
        Level = LogLevel.Error,
        Message = "A registration rollback could not delete the account it created {AccountId} "
            + "{ProviderStatus} {ProviderErrorCode}")]
    private partial void LogRollbackFailed(Guid accountId, int? providerStatus, string? providerErrorCode);

    [LoggerMessage(
        EventId = 50,
        Level = LogLevel.Error,
        Message = "A registration rollback could not detach the person row from the account being deleted "
            + "{AccountId}")]
    private partial void LogDetachFailed(Guid accountId, Exception failure);

    [LoggerMessage(
        EventId = 52,
        Level = LogLevel.Error,
        Message = "An abandoned registration could not be looked up by the address it was opened for "
            + "{ProviderStatus} {ProviderErrorCode}")]
    private partial void LogAbandonLookupFailed(int? providerStatus, string? providerErrorCode);

    [LoggerMessage(
        EventId = 53,
        Level = LogLevel.Error,
        Message = "An abandoned registration's flow could not be spent {FlowId}")]
    private partial void LogAbandonFailed(Guid flowId, Exception failure);

    [LoggerMessage(
        EventId = 54,
        Level = LogLevel.Error,
        Message = "A finished registration's account could not be given its name {AccountId} "
            + "{ProviderStatus} {ProviderErrorCode}")]
    private partial void LogNamingRefused(
        Guid accountId,
        int? providerStatus,
        string? providerErrorCode,
        Exception? cause);

    [LoggerMessage(
        EventId = 55,
        Level = LogLevel.Error,
        Message = "A finished registration's account could not be given its name {AccountId}")]
    private partial void LogNamingFailed(Guid accountId, Exception failure);

    [LoggerMessage(
        EventId = 56,
        Level = LogLevel.Error,
        Message = "A plain signup's household could not be provisioned {PersonId}")]
    private partial void LogHouseholdFailed(Guid personId, Exception failure);
}
