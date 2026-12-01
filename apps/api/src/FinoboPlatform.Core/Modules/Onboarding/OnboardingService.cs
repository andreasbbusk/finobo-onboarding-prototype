using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Recall;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Core.Modules.Onboarding;

/// <summary>The pre-account funnel's last step and its two neighbours. See D67 in <c>docs/api/modules/onboarding.md</c>.</summary>
public sealed partial class OnboardingService(
    Auth.Registration registration,
    IPersonProvisioner people,
    IHouseholdService household,
    PlusAddressPolicy plusAddresses,
    OnboardingCaseService cases,
    IOnboardingRepository onboardingRepository,
    IOnboardingRecallRepository onboardingRecallRepository,
    ICalculatorRunner calculators,
    IAnalyticsClient analytics,
    RequestAnalyticsService requestAnalytics,
    ILogger<OnboardingService> logger)
{
    /// <summary>
    /// Consent provenance for everything collected on the signup form. The function defaults to
    /// the same value; stating it keeps the provenance the caller's.
    /// </summary>
    private const string ConsentSource = "signup_form";

    /// <summary>Persists the whole case onto a person row with no login, and opens their registration.</summary>
    /// <returns>The registration flow's id, which the confirmation step presents with the mailed code.</returns>
    /// <exception cref="BadRequestException">The contact's address is a plus address the policy refuses.</exception>
    /// <exception cref="ConflictException">The address already has an account.</exception>
    /// <exception cref="BadRequestException">The invite token is blank or dead, or the address is on someone else's row.</exception>
    /// <exception cref="NotFoundException">The person row vanished between two writes.</exception>
    /// <exception cref="InternalErrorException">Any of the writes failed.</exception>
    public async Task<Guid> CreateAccountAsync(
        AccountRegistration submitted,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(submitted);

        plusAddresses.ThrowIfRefused(submitted.Contact.Email);

        // No compensation: a refused write or tenant leaves the person this request wrote (D143).
        var personId = submitted.InviteToken is { } inviteToken
            ? await InvitedPersonAsync(inviteToken, submitted.Contact.Email, cancellationToken)
            : await SignupPersonAsync(submitted.Contact, cancellationToken);

        await PersistAsync(personId, submitted, cancellationToken);
        await RunCalculatorAsync(personId, submitted, cancellationToken);

        // An invite already has a household, so its size goes unused.
        if (submitted.InviteToken is null)
        {
            await household.CreateHouseholdAsync(
                personId, submitted.Adults, submitted.Children, HouseholdEconomy.None, cancellationToken);
        }

        return await registration.StartForOnboardingAsync(
            personId,
            Registering(submitted.Contact),
            cancellationToken);
    }

    /// <summary>Redeems the mailed code, links the account to the case, and closes the write window.</summary>
    /// <returns>The account and the session its registration issued.</returns>
    /// <exception cref="BadRequestException">Unknown flow, expired, spent, a wrong code, or the invite went dead since create-account.</exception>
    /// <exception cref="NotFoundException">The person row went away before it could be stamped.</exception>
    public async Task<Authentication> ConfirmAccountAsync(
        Guid flowId,
        string code,
        CancellationToken cancellationToken)
    {
        var confirmed = await registration.ConfirmForOnboardingAsync(flowId, code, cancellationToken);

        try
        {
            await RefuseLostInviteAsync(confirmed.PersonId, cancellationToken);

            // Completing onboarding closes the write window the previous request used (D127).
            await CompleteAsync(confirmed.PersonId, cancellationToken);
        }
        catch
        {
            await registration.RollBackAsync(confirmed.Granted.User.Id);
            throw;
        }

        // Only now: before the stamp succeeded, a rollback could still delete the account.
        await registration.NameAsync(confirmed);

        analytics.Capture(confirmed.Granted.User.Id.ToString(), AnalyticsEvent.OnboardingAccountCreated);

        return confirmed.Granted;
    }

    /// <summary>The figures the person's newest onboarding run showed, and the kinds of their goals.</summary>
    /// <exception cref="NotFoundException">The caller has no person row at all.</exception>
    public async Task<OnboardingRecall> GetResultAsync(
        Guid authUserId,
        CancellationToken cancellationToken) =>
        await onboardingRecallRepository.FindRecallAsync(authUserId, cancellationToken)
            ?? throw new NotFoundException(AuthMessages.PersonNotFound);

    /// <summary>
    /// Records a pre-account caller's answer to the economic check. It cannot fail: a throw from the
    /// analytics event is logged and the endpoint still answers 204.
    /// </summary>
    /// <param name="accepted"><c>false</c> when the caller declined the check.</param>
    public void AcceptEconomicCheck(bool accepted)
    {
        LogEconomicCheckAnswered(accepted);

        // Either answer completes the lead (D194); without consent there are no browser ids and nothing is sent.
        try
        {
            requestAnalytics.Capture(
                AnalyticsEvent.OnboardingLeadSubmittedFull,
                new Dictionary<string, object>(StringComparer.Ordinal) { ["accepted_economic_check"] = accepted });

            // Under the names and property the browser used to send, so its insights keep working (D199).
            requestAnalytics.Capture(
                accepted ? AnalyticsEvent.CalculatorEconomicCheckAccepted : AnalyticsEvent.CalculatorEconomicCheckDeclined,
                new Dictionary<string, object>(StringComparer.Ordinal) { ["accepted"] = accepted });
        }
        catch (Exception failure)
        {
            // Deliberately wide: the handoff is best-effort and the endpoint's contract is
            // that it answers 204 either way.
            LogLeadHandoffFailed(failure);
        }
    }

    private async Task<Guid> InvitedPersonAsync(string inviteToken, string email, CancellationToken cancellationToken)
    {
        // Before any account work: a blank token is not an omitted one.
        if (string.IsNullOrWhiteSpace(inviteToken))
        {
            throw new BadRequestException(OnboardingMessages.InviteTokenInvalid);
        }

        var invitedPersonId = await household.FindSignupInvitedPersonAsync(inviteToken, cancellationToken);
        var existingPerson = await onboardingRepository.FindByEmailAsync(email, cancellationToken);

        return existingPerson is null || existingPerson.Id == invitedPersonId
            ? invitedPersonId
            : throw existingPerson.EmailRefusal();
    }

    private async Task<Guid> SignupPersonAsync(OnboardingContact contact, CancellationToken cancellationToken)
    {
        var existingPerson = await onboardingRepository.FindByEmailAsync(contact.Email, cancellationToken);

        if (existingPerson is not null && !existingPerson.IsAbandonedSignupFrom(contact.Phone))
        {
            throw existingPerson.EmailRefusal();
        }

        if (existingPerson is not null)
        {
            await onboardingRepository.DeleteAbandonedAsync(existingPerson.Id, contact.Phone, cancellationToken);
        }

        return await people.CreateAsync(Unclaimed(contact), cancellationToken);
    }

    /// <summary>Refuses confirm when a shared household no longer has a live invite.</summary>
    private async Task RefuseLostInviteAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = await onboardingRepository.FindAsync(personId, cancellationToken);

        if (person is { MayKeepSignupLogin: false })
        {
            throw new BadRequestException(OnboardingMessages.InviteTokenInvalid);
        }
    }

    /// <summary>The four writes, in order. A failure in any of them is fatal, unlike the calculator's.</summary>
    private async Task<Guid> PersistAsync(
        Guid personId,
        AccountRegistration submitted,
        CancellationToken cancellationToken)
    {
        var propertyId = await cases.WriteAsync(
            personId,
            new OnboardingCase(submitted.Property, submitted.Goals, submitted.Loans),
            cancellationToken);

        var written = await onboardingRepository
            .SaveContactAsync(personId, submitted.Contact, ConsentSource, cancellationToken);

        return written
            ? propertyId
            : throw new NotFoundException(OnboardingMessages.PersonNotFoundAfterRegistration);
    }

    /// <summary>Stamps the confirmed phone and completed onboarding, closing the write window.</summary>
    /// <exception cref="NotFoundException">The person row went between two writes.</exception>
    private async Task CompleteAsync(Guid personId, CancellationToken cancellationToken)
    {
        var completed = await onboardingRepository
            .CompleteRegistrationAsync(personId, cancellationToken);

        if (!completed)
        {
            throw new NotFoundException(OnboardingMessages.PersonNotFoundAfterRegistration);
        }
    }

    /// <summary>
    /// Stores a run over the case just written, which is all <c>GET /onboarding/result</c> serves; a case
    /// the calculator cannot take, such as one with no estimated value, stores none.
    /// </summary>
    private async Task RunCalculatorAsync(
        Guid personId,
        AccountRegistration submitted,
        CancellationToken cancellationToken)
    {
        // The loans and property the writes above were given, so the run references the rows they wrote.
        await calculators.RunForPersonAsync(
            personId,
            CalculatorProperty.Of(submitted.Property),
            submitted.Loans,
            cancellationToken);
    }

    /// <summary>The person row the case is written onto, created before any account exists.</summary>
    private static UnclaimedPerson Unclaimed(OnboardingContact contact) =>
        new(new PersonContact(contact.Email, contact.Phone), contact.FirstName, contact.LastName);

    /// <summary>Who the registration is opened for.</summary>
    private static RegistrationContact Registering(OnboardingContact contact) =>
        new(contact.Email, contact.FirstName, contact.LastName);

    // The number is deliberately not on this line. Log lines here are not redacted on the
    // way out, and the house rule is that a line meant to be queried in bulk carries no
    // caller-supplied value; the number is reachable through the analytics event above.
    [LoggerMessage(
        EventId = 30,
        Level = LogLevel.Information,
        Message = "Pre-account economic check answer recorded {AcceptedEconomicCheck}")]
    private partial void LogEconomicCheckAnswered(bool acceptedEconomicCheck);

    [LoggerMessage(
        EventId = 31,
        Level = LogLevel.Error,
        Message = "Pre-account onboarding: full lead handoff failed")]
    private partial void LogLeadHandoffFailed(Exception failure);
}
