using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Recall;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Examples;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Onboarding;

/// <summary>The registration saga one layer below HTTP.</summary>
public sealed class OnboardingServiceTests
{
    /// <summary>The length the provider mails.</summary>
    private const string Code = "12345678";

    private static readonly string[] PersistSteps =
    [
        "StartSessionAsync",
        "SaveGoalsAsync",
        "SaveLoansAsync",
        "SaveContactAsync",
    ];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_account_runs_the_four_writes_and_leaves_the_window_open()
    {
        var flow = new OnboardingFlow();

        await flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation);

        // The completion stamp is the confirmation step's, because the window it closes is
        // what the four writes above need (D127).
        Assert.Equal(PersistSteps, flow.OnboardingRepository.Calls);
    }

    [Fact]
    public async Task Create_account_creates_the_person_row_with_no_login()
    {
        var flow = new OnboardingFlow();

        await flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation);

        var created = Assert.Single(flow.People.Created);
        Assert.Equal(OnboardingFlow.Email, created.Contact.Email);
        Assert.Equal(OnboardingFlow.Phone, created.Contact.Phone);
        Assert.Equal("Ada", created.FirstName);
        Assert.Equal("Lovelace", created.LastName);
        Assert.Empty(flow.People.Provisioned);
        Assert.Empty(flow.People.Linked);
        Assert.Equal(["CreateHouseholdAsync"], flow.Household.Calls);
    }

    [Fact]
    public async Task Create_account_opens_the_registration_for_the_person_it_created()
    {
        var flow = new OnboardingFlow();

        var flowId = await flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation);

        Assert.Equal(flowId, flow.Flows.Flow?.Id);
        Assert.Equal(RecordingPersonProvisioner.PersonId, flow.Flows.Flow?.PersonId);
        Assert.Equal(OnboardingFlow.Email, flow.Flows.Flow?.Address);
        Assert.Equal((OnboardingFlow.Email, "Ada", "Lovelace"), flow.Registrar.Started);
    }

    [Fact]
    public async Task Create_account_creates_the_person_before_it_writes_the_case()
    {
        var flow = new OnboardingFlow { People = { CreateFailure = new InternalErrorException("no row") } };

        await Assert.ThrowsAsync<InternalErrorException>(
            () => flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation));

        Assert.Empty(flow.OnboardingRepository.Calls);
    }

    [Fact]
    public async Task Create_account_skips_the_goal_write_for_an_empty_set()
    {
        var flow = new OnboardingFlow();

        await flow.Service.CreateAccountAsync(OnboardingFlow.Registration(withGoals: false), Cancellation);

        // Skipped rather than called with an empty array: the function raises 22023 on one,
        // so that a replace can never wipe a goal set to zero.
        Assert.DoesNotContain("SaveGoalsAsync", flow.OnboardingRepository.Calls);
    }

    [Fact]
    public async Task Create_account_runs_the_calculator_for_the_person_it_created()
    {
        var flow = new OnboardingFlow();

        await flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation);

        var run = Assert.Single(flow.Calculator.Runs);
        Assert.Equal(RecordingPersonProvisioner.PersonId, run.PersonId);
        Assert.Null(run.AuthUserId);
        Assert.Equal(new CalculatorProperty(new CalculatorValuation(4_200_000, ValueSource.PublicValuation), 2300), run.Property);
        Assert.Equal(OnboardingFlow.Registration().Loans, run.Loans);
    }

    [Fact]
    public async Task Create_account_hands_the_calculator_no_value_rather_than_a_loans_debt_when_none_was_estimated()
    {
        var flow = new OnboardingFlow();
        var submitted = OnboardingFlow.Registration();
        var unvalued = submitted with { Property = submitted.Property with { EstimatedValue = null } };

        await flow.Service.CreateAccountAsync(unvalued, Cancellation);

        Assert.Equal(new CalculatorProperty(Valuation: null, 2300), Assert.Single(flow.Calculator.Runs).Property);
    }

    [Fact]
    public async Task Create_account_runs_a_corrected_value_as_user_input_whatever_the_signal_said()
    {
        var flow = new OnboardingFlow();
        var submitted = OnboardingFlow.Registration();
        var corrected = submitted with
        {
            Property = submitted.Property with { EstimatedValueSource = PropertyValueSources.UserInput },
        };

        await flow.Service.CreateAccountAsync(corrected, Cancellation);

        Assert.Equal(ValueSource.UserInput, Assert.Single(flow.Calculator.Runs).Property?.Valuation?.Source);
    }

    [Fact]
    public async Task Create_account_captures_nothing_and_reaches_no_directory()
    {
        var flow = new OnboardingFlow();

        await flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation);

        Assert.Empty(flow.Analytics.Captured);
        Assert.Empty(flow.Identity.Calls);
    }

    [Fact]
    public async Task Create_account_maps_an_address_the_provider_already_holds_to_409()
    {
        var flow = new OnboardingFlow
        {
            Registrar =
            {
                FailingCall = "StartAsync",
                Failure = new IdentityFailure(400, IdentityErrorCodes.UserAlreadyExists),
            },
        };

        var refusal = await Assert.ThrowsAsync<ConflictException>(
            () => flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation));

        Assert.Equal(AuthModuleMessages.AccountAlreadyExists, refusal.Message);
    }

    [Fact]
    public async Task Create_account_keeps_the_person_row_and_its_case_when_the_registration_is_refused()
    {
        var flow = new OnboardingFlow
        {
            Registrar =
            {
                FailingCall = "StartAsync",
                Failure = new IdentityFailure(400, IdentityErrorCodes.UserAlreadyExists),
            },
        };

        await Assert.ThrowsAsync<ConflictException>(
            () => flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation));

        // D143: the wizard's data is useful downstream, so the row it hangs off is kept.
        Assert.Equal(PersistSteps, flow.OnboardingRepository.Calls);
        Assert.Single(flow.People.Created);
        Assert.Empty(flow.People.Unlinked);
    }

    [Fact]
    public async Task Create_account_replaces_an_abandoned_signup_with_a_new_person()
    {
        var abandoned = Holder();
        var flow = new OnboardingFlow { OnboardingRepository = { EmailHolder = abandoned } };

        await flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation);

        Assert.Equal([abandoned.Id], flow.OnboardingRepository.Deleted);
        Assert.Single(flow.People.Created);
        Assert.Equal(RecordingPersonProvisioner.PersonId, flow.Flows.Flow?.PersonId);
        Assert.Equal(PersistSteps, flow.OnboardingRepository.Calls);
        Assert.Equal(["CreateHouseholdAsync"], flow.Household.Calls);
    }

    [Fact]
    public async Task Create_account_leaves_an_abandoned_signup_on_another_number_alone_and_is_a_400()
    {
        var flow = new OnboardingFlow { OnboardingRepository = { EmailHolder = Holder(phone: "+4599887766") } };

        var refusal = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation));

        Assert.Equal(OnboardingMessages.EmailAlreadyInUse, refusal.Message);
        Assert.Empty(flow.OnboardingRepository.Deleted);
        Assert.Empty(flow.People.Created);
    }

    [Fact]
    public async Task Create_account_for_an_address_whose_row_has_a_login_is_a_409_before_any_write()
    {
        var flow = new OnboardingFlow { OnboardingRepository = { EmailHolder = Holder(hasLogin: true) } };

        var refusal = await Assert.ThrowsAsync<ConflictException>(
            () => flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation));

        Assert.Equal(AuthModuleMessages.AccountAlreadyExists, refusal.Message);
        Assert.Empty(flow.OnboardingRepository.Calls);
        Assert.Empty(flow.Registrar.Calls);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public async Task Create_account_for_an_address_on_a_row_that_is_not_an_abandoned_signup_is_a_400(
        bool isLiveInvited,
        bool hasOtherMemberWithLogin,
        bool hasCompletedOnboarding)
    {
        var holder = Holder(
            isLiveInvited: isLiveInvited,
            hasInvite: isLiveInvited,
            hasOtherMemberWithLogin: hasOtherMemberWithLogin,
            hasCompletedOnboarding: hasCompletedOnboarding);
        var flow = new OnboardingFlow { OnboardingRepository = { EmailHolder = holder } };

        var refusal = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation));

        Assert.Equal(OnboardingMessages.EmailAlreadyInUse, refusal.Message);
        Assert.Empty(flow.OnboardingRepository.Calls);
        Assert.Empty(flow.People.Created);
    }

    [Fact]
    public async Task Create_account_for_an_address_named_by_an_invite_is_a_400()
    {
        var flow = new OnboardingFlow { OnboardingRepository = { EmailHolder = Holder(hasInvite: true) } };

        var refusal = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation));

        Assert.Equal(OnboardingMessages.EmailAlreadyInUse, refusal.Message);
        Assert.Empty(flow.OnboardingRepository.Deleted);
        Assert.Empty(flow.People.Created);
    }

    [Fact]
    public async Task Create_account_with_an_invite_writes_onto_the_invited_person_and_provisions_no_household()
    {
        var invitedPersonId = Guid.NewGuid();
        var flow = new OnboardingFlow { Household = { InvitedPersonId = invitedPersonId } };

        await flow.Service.CreateAccountAsync(Invited("live-token"), Cancellation);

        Assert.Empty(flow.People.Created);
        Assert.Equal(invitedPersonId, flow.Flows.Flow?.PersonId);
        Assert.Equal(PersistSteps, flow.OnboardingRepository.Calls);
        Assert.Equal(["FindSignupInvitedPersonAsync"], flow.Household.Calls);
    }

    [Fact]
    public async Task Create_account_with_a_dead_invite_is_a_400_before_any_write()
    {
        var flow = new OnboardingFlow();

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Service.CreateAccountAsync(Invited("dead-token"), Cancellation));

        Assert.Empty(flow.OnboardingRepository.Calls);
        Assert.Empty(flow.Registrar.Calls);
    }

    [Fact]
    public async Task Create_account_escalates_an_outage_ahead_of_its_own_refusal()
    {
        var flow = new OnboardingFlow
        {
            Registrar = { FailingCall = "StartAsync", Failure = new IdentityFailure(503, null) },
        };

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation));

        Assert.DoesNotContain("DeleteAccountAsync", flow.Identity.Calls);
    }

    [Theory]
    [InlineData("StartSessionAsync")]
    [InlineData("SaveGoalsAsync")]
    [InlineData("SaveLoansAsync")]
    [InlineData("SaveContactAsync")]
    public async Task A_failed_write_leaves_the_person_row_and_reaches_no_provider(string step)
    {
        var flow = new OnboardingFlow { OnboardingRepository = { FailsAt = step } };

        await Assert.ThrowsAsync<InternalErrorException>(
            () => flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation));

        Assert.Single(flow.People.Created);
        Assert.Empty(flow.Registrar.Calls);
        Assert.Empty(flow.Identity.Calls);
    }

    [Fact]
    public async Task A_person_row_that_vanished_before_the_contact_write_is_a_404()
    {
        var flow = new OnboardingFlow { OnboardingRepository = { ContactWritten = false } };

        var refusal = await Assert.ThrowsAsync<NotFoundException>(
            () => flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation));

        Assert.Equal(OnboardingMessages.PersonNotFoundAfterRegistration, refusal.Message);
        Assert.Empty(flow.Registrar.Calls);
    }

    [Fact]
    public async Task Confirm_account_links_the_account_stamps_the_person_and_answers_the_session()
    {
        var flow = new OnboardingFlow();
        var flowId = await flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation);

        var granted = await flow.Service.ConfirmAccountAsync(flowId, Code, Cancellation);

        Assert.Equal(IdentityFixtures.AccountId, granted.User.Id);
        Assert.Equal(IdentityFixtures.AccessToken, granted.Session?.AccessToken);
        Assert.Equal([(RecordingPersonProvisioner.PersonId, IdentityFixtures.AccountId)], flow.People.Linked);
        Assert.Contains("CompleteRegistrationAsync", flow.OnboardingRepository.Calls);
    }

    [Fact]
    public async Task Confirm_account_stamps_the_person_only_after_the_account_is_linked()
    {
        var flow = new OnboardingFlow { People = { LinkFailure = new ConflictException("already linked") } };
        var flowId = await flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation);

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Service.ConfirmAccountAsync(flowId, Code, Cancellation));

        // The stamp closes the write window, so writing it for an account the person could
        // not take would leave the case frozen against a login it never got.
        Assert.DoesNotContain("CompleteRegistrationAsync", flow.OnboardingRepository.Calls);
    }

    [Fact]
    public async Task Confirm_account_captures_the_funnel_event_against_the_new_account()
    {
        var flow = new OnboardingFlow();
        var flowId = await flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation);

        await flow.Service.ConfirmAccountAsync(flowId, Code, Cancellation);

        Assert.Contains(
            flow.Analytics.Captured,
            captured => captured.Name == AnalyticsEvent.OnboardingAccountCreated
                && captured.DistinctId == IdentityFixtures.AccountId.ToString());
    }

    [Fact]
    public async Task A_stamp_that_finds_no_person_row_deletes_the_account_and_keeps_the_case()
    {
        var flow = new OnboardingFlow { OnboardingRepository = { RegistrationCompleted = false } };
        var flowId = await flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation);

        await Assert.ThrowsAsync<NotFoundException>(
            () => flow.Service.ConfirmAccountAsync(flowId, Code, Cancellation));

        Assert.Contains("DeleteAccountAsync", flow.Identity.Calls);
        Assert.Equal([IdentityFixtures.AccountId], flow.People.Unlinked);
        Assert.Single(flow.People.Created);
    }

    [Fact]
    public async Task Confirm_account_rolls_back_a_login_on_a_household_row_whose_invite_died()
    {
        var flow = new OnboardingFlow { OnboardingRepository = { Person = Holder(hasLogin: true, hasOtherMemberWithLogin: true) } };
        var flowId = await flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation);

        var refusal = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Service.ConfirmAccountAsync(flowId, Code, Cancellation));

        Assert.Equal(OnboardingMessages.InviteTokenInvalid, refusal.Message);
        Assert.Contains("DeleteAccountAsync", flow.Identity.Calls);
        Assert.DoesNotContain("CompleteRegistrationAsync", flow.OnboardingRepository.Calls);
    }

    // Read at the moment of the write: the stamp is the funnel's last step that can roll the
    // account back, so it has to be behind the name.
    [Fact]
    public async Task Confirm_account_names_the_account_once_the_stamp_has_succeeded()
    {
        var flow = new OnboardingFlow();
        var flowId = await flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation);
        var stampedWhenNamed = false;
        flow.Identity.WhenNamed = () =>
            stampedWhenNamed = flow.OnboardingRepository.Calls.Contains("CompleteRegistrationAsync");

        await flow.Service.ConfirmAccountAsync(flowId, Code, Cancellation);

        Assert.Equal([(IdentityFixtures.AccountId, new AccountName("Ada", "Lovelace"))], flow.Identity.Names);
        Assert.True(stampedWhenNamed);
        Assert.Empty(flow.Issues.Captured);
    }

    // The account is deleted a moment later, so a name written onto it, or a naming issue
    // raised against it, would describe an account that no longer exists.
    [Fact]
    public async Task A_stamp_that_fails_names_nothing_and_reports_no_naming_failure()
    {
        var flow = new OnboardingFlow { OnboardingRepository = { RegistrationCompleted = false } };
        var flowId = await flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation);

        await Assert.ThrowsAsync<NotFoundException>(
            () => flow.Service.ConfirmAccountAsync(flowId, Code, Cancellation));

        Assert.Empty(flow.Identity.Names);
        Assert.DoesNotContain(flow.Issues.Captured, issue => issue.Message == AuthModuleMessages.NamingFailed);
        Assert.Contains("DeleteAccountAsync", flow.Identity.Calls);
    }

    [Fact]
    public async Task A_rollback_the_directory_refuses_leaves_the_original_failure_standing()
    {
        var flow = new OnboardingFlow
        {
            OnboardingRepository = { RegistrationCompleted = false },
            Identity = { FailingCall = "DeleteAccountAsync", Failure = new IdentityFailure(500, "unexpected") },
        };
        var flowId = await flow.Service.CreateAccountAsync(OnboardingFlow.Registration(), Cancellation);

        await Assert.ThrowsAsync<NotFoundException>(
            () => flow.Service.ConfirmAccountAsync(flowId, Code, Cancellation));

        Assert.Contains("DeleteAccountAsync", flow.Identity.Calls);
    }

    [Fact]
    public async Task Confirm_account_refuses_a_flow_id_that_names_nothing()
    {
        var flow = new OnboardingFlow();

        var refusal = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Service.ConfirmAccountAsync(Guid.NewGuid(), Code, Cancellation));

        Assert.Equal(AuthModuleMessages.InvalidSignUpCode, refusal.Message);
    }

    [Fact]
    public async Task Get_result_answers_the_newest_runs_figures_and_the_goal_kinds()
    {
        var recalled = new OnboardingRecall(SpecExampleFigures.One, [GoalKind.Room]);
        var flow = new OnboardingFlow { OnboardingRecallRepository = { Recalled = recalled } };

        var result = await flow.Service.GetResultAsync(IdentityFixtures.AccountId, Cancellation);

        Assert.Same(recalled, result);
    }

    [Fact]
    public async Task Get_result_for_a_caller_with_no_person_row_is_a_404()
    {
        var flow = new OnboardingFlow();

        await Assert.ThrowsAsync<NotFoundException>(
            () => flow.Service.GetResultAsync(IdentityFixtures.AccountId, Cancellation));
    }

    [Theory]
    [InlineData(true, AnalyticsEvent.CalculatorEconomicCheckAccepted)]
    [InlineData(false, AnalyticsEvent.CalculatorEconomicCheckDeclined)]
    public void Either_answer_to_the_economic_check_captures_the_lead_and_the_answer_against_the_posthog_id(bool accepted, string answerEvent)
    {
        var flow = new OnboardingFlow("ph-1");

        flow.Service.AcceptEconomicCheck(accepted);

        Assert.Equal([AnalyticsEvent.OnboardingLeadSubmittedFull, answerEvent], flow.Analytics.Captured.Select(captured => captured.Name));
        Assert.All(flow.Analytics.Captured, captured => Assert.Equal("ph-1", captured.DistinctId));
        Assert.Equal(accepted, flow.Analytics.Captured[0].Properties?["accepted_economic_check"]);
        Assert.Equal(new Dictionary<string, object> { ["accepted"] = accepted }, flow.Analytics.Captured[1].Properties);
    }

    [Theory]
    [InlineData("session-1")]
    [InlineData(null)]
    [InlineData("")]
    public void Both_economic_check_events_carry_the_posthog_session_id_only_when_one_was_sent(string? sessionId)
    {
        var flow = new OnboardingFlow("ph-1", sessionId);

        flow.Service.AcceptEconomicCheck(accepted: true);

        Assert.Equal(2, flow.Analytics.Captured.Count);
        Assert.All(
            flow.Analytics.Captured,
            captured => Assert.Equal(sessionId is { Length: > 0 } ? sessionId : null, captured.Properties!.GetValueOrDefault("$session_id")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void An_answer_without_a_posthog_id_captures_nothing(string? posthogDistinctId)
    {
        var flow = new OnboardingFlow(posthogDistinctId, "session-1");

        flow.Service.AcceptEconomicCheck(accepted: true);

        Assert.Empty(flow.Analytics.Captured);
    }

    private static ExistingPerson Holder(
        string phone = OnboardingFlow.Phone,
        bool hasLogin = false,
        bool isLiveInvited = false,
        bool hasInvite = false,
        bool hasOtherMemberWithLogin = false,
        bool hasCompletedOnboarding = false) =>
        new(
            Guid.NewGuid(),
            phone,
            hasLogin,
            isLiveInvited,
            hasInvite,
            hasOtherMemberWithLogin,
            hasCompletedOnboarding);

    private static AccountRegistration Invited(string inviteToken) =>
        OnboardingFlow.Registration() with { InviteToken = inviteToken };
}
