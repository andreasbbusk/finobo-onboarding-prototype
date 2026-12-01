using FinoboPlatform.Core;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Infrastructure.Identity;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Auth;

/// <summary>The registration flow: start, confirm, attempts, and compensation.</summary>
public sealed class RegistrationTests
{
    /// <summary>The length the provider mails.</summary>
    private const string Code = "12345678";

    private const string Email = "ny.kunde@finobo.dk";

    /// <summary>The funnel's start creates no person itself.</summary>
    private static readonly Guid PersonId = RecordingPersonProvisioner.PersonId;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Sign_up_creates_the_person_row_before_it_reaches_the_provider()
    {
        var flow = new AuthFlow();

        await flow.Registrations.SignUpAsync(Contact(), Cancellation);

        var created = Assert.Single(flow.People.Created);
        Assert.Equal(Email, created.Contact.Email);
        Assert.Null(created.Contact.Phone);
        Assert.Equal("Ada", created.FirstName);
        Assert.Equal("Lovelace", created.LastName);

        // No account exists yet, so nothing links one.
        Assert.Empty(flow.People.Linked);
        Assert.Empty(flow.People.Provisioned);
    }

    [Fact]
    public async Task Sign_up_creates_one_household_for_the_person()
    {
        var flow = new AuthFlow();

        await flow.Registrations.SignUpAsync(Contact(), Cancellation);

        Assert.Equal(["CreateHouseholdAsync"], flow.Household.Calls);
    }

    [Fact]
    public async Task Sign_up_retries_a_refused_household_write()
    {
        var flow = new AuthFlow();
        flow.Household.RefusalsRemaining = 1;

        await flow.Registrations.SignUpAsync(Contact(), Cancellation);

        Assert.Equal(["CreateHouseholdAsync", "CreateHouseholdAsync"], flow.Household.Calls);
        Assert.NotNull(flow.Flows.Flow);
    }

    [Fact]
    public async Task Sign_up_still_opens_when_the_household_write_keeps_failing()
    {
        var flow = new AuthFlow();
        flow.Household.RefusalsRemaining = 2;

        var flowId = await flow.Registrations.SignUpAsync(Contact(), Cancellation);

        Assert.Equal(flowId, flow.Flows.Flow?.Id);
        Assert.Equal(["CreateHouseholdAsync", "CreateHouseholdAsync"], flow.Household.Calls);
        Assert.Single(flow.People.Created);
        Assert.Equal(AuthModuleMessages.HouseholdFailed, Assert.Single(flow.Issues.Captured).Message);
    }

    [Fact]
    public async Task Sign_up_opens_the_flow_against_the_person_it_created()
    {
        var flow = new AuthFlow();

        var flowId = await flow.Registrations.SignUpAsync(Contact(), Cancellation);

        Assert.Equal(flowId, flow.Flows.Flow?.Id);
        Assert.Equal(RecordingPersonProvisioner.PersonId, flow.Flows.Flow?.PersonId);
        Assert.Equal(Email, flow.Flows.Flow?.Address);
        Assert.Equal(ScriptedIdentityRegistration.IssuedContinuationToken, flow.Flows.Flow?.ContinuationToken);
        Assert.Equal(0, flow.Flows.Flow?.Attempts);
    }

    [Fact]
    public async Task Sign_up_carries_the_names_to_the_provider_as_attributes()
    {
        var flow = new AuthFlow();

        await flow.Registrations.SignUpAsync(Contact(), Cancellation);

        Assert.Equal((Email, "Ada", "Lovelace"), flow.Registrar.Started);
    }

    [Fact]
    public async Task A_flow_expires_at_the_policys_distance_from_now()
    {
        var flow = new AuthFlow();

        await flow.Registrations.SignUpAsync(Contact(), Cancellation);

        Assert.Equal(AuthFlow.Now + SignUpPolicy.FlowTtl, flow.Flows.Flow?.ExpiresAt);
    }

    // A literal, because the test above holds for any value of the constant.
    [Fact]
    public void An_open_registration_stays_redeemable_for_fifteen_minutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(15), SignUpPolicy.FlowTtl);
    }

    [Fact]
    public async Task Sign_up_keeps_the_person_row_when_the_provider_refuses_the_address()
    {
        var flow = Refusing("StartAsync", IdentityErrorCodes.UserAlreadyExists);

        var refusal = await Assert.ThrowsAsync<ConflictException>(
            () => flow.Registrations.SignUpAsync(Contact(), Cancellation));

        // Sign-up discloses existence by design, and D143 keeps the row.
        Assert.Equal(AuthModuleMessages.AccountAlreadyExists, refusal.Message);
        Assert.Single(flow.People.Created);
        Assert.Null(flow.Flows.Flow);
    }

    [Fact]
    public async Task An_invitee_start_stores_the_last_name_with_the_flow()
    {
        var flow = new AuthFlow();

        await flow.Registrations.StartForInviteeAsync(PersonId, Contact(), Cancellation);

        Assert.Equal([nameof(ScriptedSignUpFlowRepository.StartWithLastNameAsync)], flow.Flows.Calls);
        Assert.Equal(Contact().LastName, flow.Flows.LastName);
        Assert.Empty(flow.Household.Calls);
    }

    [Fact]
    public async Task An_invitee_start_the_provider_refuses_stores_neither_flow_nor_last_name()
    {
        var flow = Refusing("StartAsync", IdentityErrorCodes.UserAlreadyExists);

        await Assert.ThrowsAsync<ConflictException>(
            () => flow.Registrations.StartForInviteeAsync(PersonId, Contact(), Cancellation));

        Assert.Empty(flow.Flows.Calls);
        Assert.Null(flow.Flows.LastName);
    }

    [Fact]
    public async Task Any_other_client_side_refusal_of_the_start_is_a_400()
    {
        var flow = Refusing("StartAsync", "attribute_validation_failed");

        var refusal = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.SignUpAsync(Contact(), Cancellation));

        Assert.Equal(AuthModuleMessages.SignUpFailed, refusal.Message);
    }

    [Fact]
    public async Task An_outage_at_the_start_escalates_ahead_of_the_modules_own_refusal()
    {
        var flow = new AuthFlow
        {
            Registrar = { FailingCall = "StartAsync", Failure = new IdentityFailure(503, null) },
        };

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Registrations.SignUpAsync(Contact(), Cancellation));
    }

    [Fact]
    public async Task A_start_that_opens_no_flow_answers_404_for_a_person_that_is_not_there()
    {
        var flow = new AuthFlow { Flows = { HasPerson = false } };

        await Assert.ThrowsAsync<NotFoundException>(
            () => flow.Registrations.StartForOnboardingAsync(Guid.NewGuid(), Contact(), Cancellation));
    }

    [Fact]
    public async Task The_funnels_start_opens_its_flow_under_its_own_kind()
    {
        var flow = new AuthFlow();

        await flow.Registrations.StartForOnboardingAsync(PersonId, Contact(), Cancellation);

        Assert.Equal(SignUpFlowKind.OnboardingSignUp, flow.Flows.Flow?.Kind);
        Assert.Empty(flow.Household.Calls);
    }

    [Fact]
    public async Task A_plain_sign_up_opens_its_flow_under_its_own_kind()
    {
        var flow = new AuthFlow();

        await flow.Registrations.SignUpAsync(Contact(), Cancellation);

        Assert.Equal(SignUpFlowKind.SignUp, flow.Flows.Flow?.Kind);
    }

    // Only the funnel's confirm stamps completion, so crossing them reaches a state nothing repairs.
    [Fact]
    public async Task The_funnels_flow_is_refused_at_the_plain_confirm()
    {
        var (flow, flowId) = await OpenedForOnboardingAsync();

        var refusal = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Equal(AuthModuleMessages.InvalidSignUpCode, refusal.Message);
        Assert.Empty(flow.Registrar.Codes);
        Assert.NotNull(flow.Flows.Flow);
    }

    [Fact]
    public async Task A_plain_sign_ups_flow_is_refused_at_the_funnels_confirm()
    {
        var (flow, flowId) = await OpenedAsync();

        var refusal = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmForOnboardingAsync(flowId, Code, Cancellation));

        Assert.Equal(AuthModuleMessages.InvalidSignUpCode, refusal.Message);
        Assert.Empty(flow.Registrar.Codes);
        Assert.NotNull(flow.Flows.Flow);
    }

    [Fact]
    public async Task Each_confirm_accepts_its_own_kind()
    {
        var (plain, plainId) = await OpenedAsync();
        var (funnel, funnelId) = await OpenedForOnboardingAsync();

        await plain.Registrations.ConfirmAsync(plainId, Code, Cancellation);
        await funnel.Registrations.ConfirmForOnboardingAsync(funnelId, Code, Cancellation);

        Assert.Equal([Code], plain.Registrar.Codes);
        Assert.Equal([Code], funnel.Registrar.Codes);
    }

    // A funnel customer whose code never arrived has no other recourse.
    [Fact]
    public async Task The_resend_serves_the_funnels_flow_as_well_as_the_plain_one()
    {
        var (plain, plainId) = await OpenedAsync();
        var (funnel, funnelId) = await OpenedForOnboardingAsync();

        await plain.Registrations.ResendCodeAsync(plainId, Cancellation);
        await funnel.Registrations.ResendCodeAsync(funnelId, Cancellation);

        Assert.Single(plain.Registrar.Presented);
        Assert.Single(funnel.Registrar.Presented);
    }

    [Fact]
    public async Task Confirm_presents_the_code_and_a_password_the_tenants_rule_accepts()
    {
        var (flow, flowId) = await OpenedAsync();

        await flow.Registrations.ConfirmAsync(flowId, Code, Cancellation);

        Assert.Equal([Code], flow.Registrar.Codes);
        var password = Assert.Single(flow.Registrar.Passwords);
        Assert.True(AuthFieldRules.MeetsPasswordPolicy(password));
    }

    [Fact]
    public async Task Confirm_links_the_account_to_the_person_the_flow_names()
    {
        var (flow, flowId) = await OpenedAsync();

        var confirmed = await flow.Registrations.ConfirmAsync(flowId, Code, Cancellation);

        Assert.Equal(RecordingPersonProvisioner.PersonId, confirmed.PersonId);
        Assert.Equal([(RecordingPersonProvisioner.PersonId, IdentityFixtures.AccountId)], flow.People.Linked);
        Assert.Equal(IdentityFixtures.AccountId, confirmed.Granted.User.Id);
        Assert.Equal(IdentityFixtures.AccessToken, confirmed.Granted.Session?.AccessToken);
    }

    [Fact]
    public async Task Confirm_links_only_under_the_address_the_code_was_mailed_to()
    {
        var (flow, flowId) = await OpenedAsync();

        await flow.Registrations.ConfirmAsync(flowId, Code, Cancellation);

        Assert.Equal([Email], flow.People.LinkedAddresses);
    }

    // A row linked or readdressed after the flow was read is a refusal like any other at confirm.
    [Fact]
    public async Task A_confirm_whose_link_is_refused_answers_the_same_400_as_a_wrong_code()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.People.LinkFailure = new ConflictException("the row holds another address");

        var refused = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Equal(AuthModuleMessages.InvalidSignUpCode, refused.Message);
    }

    [Fact]
    public async Task Confirm_spends_the_flow_so_the_same_code_cannot_be_presented_twice()
    {
        var (flow, flowId) = await OpenedAsync();

        await flow.Registrations.ConfirmAsync(flowId, Code, Cancellation);

        Assert.Null(flow.Flows.Flow);
        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));
    }

    [Fact]
    public async Task Confirm_captures_the_funnel_event_against_the_new_account()
    {
        var (flow, flowId) = await OpenedAsync();

        await flow.Registrations.ConfirmAsync(flowId, Code, Cancellation);

        var captured = Assert.Single(flow.Analytics.Captured);
        Assert.Equal(AnalyticsEvent.AuthSignedUp, captured.Name);
        Assert.Equal(IdentityFixtures.AccountId.ToString(), captured.DistinctId);
    }

    [Fact]
    public async Task Confirm_carries_the_handle_the_provider_returned_forward()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Registrar.FailingCall = "CompleteAsync";
        flow.Registrar.Failure = new IdentityFailure(400, "invalid_grant");
        flow.Registrar.CodeRefused = true;
        flow.Registrar.RefusalToken = "a-fresh-handle";

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        // Every answer supersedes the handle, refusals included.
        Assert.Equal("a-fresh-handle", flow.Flows.Flow?.ContinuationToken);
    }

    [Fact]
    public async Task Confirm_charges_an_attempt_for_a_refusal_of_the_code_step()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Registrar.FailingCall = "CompleteAsync";
        flow.Registrar.Failure = new IdentityFailure(400, "invalid_grant");
        flow.Registrar.CodeRefused = true;

        var refusal = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Equal(AuthModuleMessages.InvalidSignUpCode, refusal.Message);
        Assert.Equal(1, flow.Flows.Flow?.Attempts);
    }

    [Fact]
    public async Task Confirm_refunds_the_attempt_for_a_refusal_of_a_later_step()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Registrar.FailingCall = "CompleteAsync";
        flow.Registrar.Failure = new IdentityFailure(400, "invalid_grant");
        flow.Registrar.CodeRefused = false;

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        // Read off the calls: a refusal this late spends the flow, leaving no row to count from.
        Assert.Contains("RefundAsync", flow.Flows.Calls);
    }

    // The client marks a statusless answer at the code step as the code's, so Core must not.
    [Fact]
    public async Task Confirm_refunds_the_attempt_when_the_provider_is_down_at_the_code_step()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Registrar.FailingCall = "CompleteAsync";
        flow.Registrar.Failure = new IdentityFailure(503, null);
        flow.Registrar.CodeRefused = true;

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Equal(0, flow.Flows.Flow?.Attempts);
    }

    [Fact]
    public async Task Confirm_refunds_the_attempt_when_the_provider_rate_limits_the_code_step()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Registrar.FailingCall = "CompleteAsync";
        flow.Registrar.Failure = new IdentityFailure(429, null);
        flow.Registrar.CodeRefused = true;

        await Assert.ThrowsAsync<TooManyRequestsException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Equal(0, flow.Flows.Flow?.Attempts);
    }

    [Fact]
    public async Task Confirm_consumes_the_flow_without_a_refund_for_a_code_the_provider_accepted()
    {
        var (flow, flowId) = await OpenedAsync();

        await flow.Registrations.ConfirmAsync(flowId, Code, Cancellation);

        Assert.Null(flow.Flows.Flow);
        Assert.DoesNotContain("RefundAsync", flow.Flows.Calls);
    }

    [Fact]
    public async Task Confirm_stops_accepting_a_flow_once_its_attempts_are_spent()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Flows.Flow = flow.Flows.Flow! with { Attempts = SignUpPolicy.MaxAttempts };

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Empty(flow.Registrar.Codes);
    }

    [Fact]
    public async Task Confirm_refuses_a_code_whose_flow_has_expired()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Flows.Flow = flow.Flows.Flow! with { ExpiresAt = AuthFlow.Now };

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));
    }

    [Fact]
    public async Task Confirm_accepts_the_code_up_to_the_last_instant_before_expiry()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Flows.Flow = flow.Flows.Flow! with { ExpiresAt = AuthFlow.Now.AddTicks(1) };

        await flow.Registrations.ConfirmAsync(flowId, Code, Cancellation);

        Assert.Equal([Code], flow.Registrar.Codes);
    }

    [Fact]
    public async Task Confirm_refuses_a_flow_id_that_names_nothing()
    {
        var flow = new AuthFlow();

        var refusal = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(Guid.NewGuid(), Code, Cancellation));

        Assert.Equal(AuthModuleMessages.InvalidSignUpCode, refusal.Message);
        Assert.Empty(flow.Registrar.Calls);
    }

    [Fact]
    public async Task Confirm_refuses_one_flows_code_presented_against_another_flows_id()
    {
        var (flow, _) = await OpenedAsync();

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(Guid.NewGuid(), Code, Cancellation));

        Assert.Empty(flow.Registrar.Codes);
    }

    [Fact]
    public async Task Confirm_writes_the_persons_name_onto_the_new_account()
    {
        var (flow, flowId) = await OpenedAsync();

        await flow.Registrations.ConfirmAsync(flowId, Code, Cancellation);

        Assert.Equal([(IdentityFixtures.AccountId, new AccountName("Ada", "Lovelace"))], flow.Identity.Names);
        Assert.Empty(flow.Issues.Captured);
    }

    // Read at the moment of the write: the attach is the plain sign-up's last step that can
    // roll the account back, so both of its writes have to be behind the name.
    [Fact]
    public async Task Confirm_names_the_account_only_once_the_attach_has_finished()
    {
        var (flow, flowId) = await OpenedAsync();
        var attachedWhenNamed = false;
        flow.Identity.WhenNamed = () =>
            attachedWhenNamed = flow.People.Linked.Count == 1 && flow.Flows.Calls.Contains("ConsumeAsync");

        await flow.Registrations.ConfirmAsync(flowId, Code, Cancellation);

        Assert.Single(flow.Identity.Names);
        Assert.True(attachedWhenNamed);
    }

    [Fact]
    public async Task A_confirm_that_cannot_link_names_nothing()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.People.LinkFailure = new ConflictException("the row already carries an account");

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Empty(flow.Identity.Names);
        Assert.DoesNotContain(flow.Issues.Captured, issue => issue.Message == AuthModuleMessages.NamingFailed);
    }

    // The spend is the attach's last write, so a failure there is the latest one that deletes
    // the account.
    [Fact]
    public async Task A_confirm_that_cannot_spend_the_flow_names_nothing()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Flows.ConsumeFailure = new InternalErrorException("the flow write was refused");

        await Assert.ThrowsAsync<InternalErrorException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Empty(flow.Identity.Names);
        Assert.Contains("DeleteAccountAsync", flow.Identity.Calls);
    }

    // The funnel still has its completion stamp to run, which can roll the account back, so
    // the name is its caller's to write once that has succeeded.
    [Fact]
    public async Task The_funnels_confirm_leaves_the_name_to_its_caller()
    {
        var (flow, flowId) = await OpenedForOnboardingAsync();

        var confirmed = await flow.Registrations.ConfirmForOnboardingAsync(flowId, Code, Cancellation);

        Assert.Empty(flow.Identity.Names);
        Assert.Equal(new AccountName("Ada", "Lovelace"), confirmed.Name);
    }

    // The status-less failure is the one whose cause tells a timeout from an unreachable host,
    // so it has to reach both the log line and the issue.
    [Fact]
    public async Task An_unreachable_directory_reports_the_cause_behind_the_refused_name()
    {
        var (flow, flowId) = await OpenedAsync();
        var cause = new HttpRequestException("Name or service not known (graph.microsoft.com:443)");
        flow.Identity.FailingCall = "SetNameAsync";
        flow.Identity.Failure = new IdentityFailure(null, null) { Cause = cause };

        await flow.Registrations.ConfirmAsync(flowId, Code, Cancellation);

        var issue = Assert.Single(flow.Issues.Captured);
        Assert.Equal<object?>(typeof(HttpRequestException).FullName, issue.Context?["cause"]);
        Assert.Contains(flow.RegistrationLogger.Entries, entry => ReferenceEquals(entry.Exception, cause));
    }

    [Fact]
    public async Task A_name_write_the_directory_never_answers_is_given_up_at_its_deadline_and_reported()
    {
        var (flow, flowId) = await OpenedAsync();
        var clock = new ManualClock(AuthFlow.Now);
        using var directory = DirectoryStub.Hanging();
        var registrations = flow.RegistrationOver(
            new EntraDirectoryClient(directory.Graph, "finobocustomerstest.onmicrosoft.com", clock),
            clock);

        var confirming = registrations.ConfirmAsync(flowId, Code, Cancellation);
        await directory.Reached.WaitAsync(Cancellation);

        clock.Advance(Timeouts.EntraAccountNaming - TimeSpan.FromTicks(1));
        Assert.Equal(0, clock.Fired);

        clock.Advance(TimeSpan.FromTicks(1));
        var confirmed = await confirming.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);

        Assert.Equal(1, clock.Fired);
        AssertRegisteredDespiteTheName(flow, confirmed);
        Assert.Contains(
            flow.RegistrationLogger.Entries,
            entry => entry.Exception is OperationCanceledException);
    }

    // A refused name leaves a working account showing no name; rolling back over it would
    // delete the account the customer just verified.
    [Fact]
    public async Task A_name_the_directory_refuses_still_finishes_the_registration_and_is_reported()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Identity.FailingCall = "SetNameAsync";
        flow.Identity.Failure = new IdentityFailure(403, "Authorization_RequestDenied");

        var confirmed = await flow.Registrations.ConfirmAsync(flowId, Code, Cancellation);

        AssertRegisteredDespiteTheName(flow, confirmed);
    }

    [Fact]
    public async Task A_fault_reaching_the_directory_for_the_name_is_reported_rather_than_thrown()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Identity.NamingFault = new InvalidOperationException("the credential could not be had");

        var confirmed = await flow.Registrations.ConfirmAsync(flowId, Code, Cancellation);

        AssertRegisteredDespiteTheName(flow, confirmed);
    }

    [Fact]
    public async Task A_person_row_holding_no_name_writes_none()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Flows.PersonName = null;

        await flow.Registrations.ConfirmAsync(flowId, Code, Cancellation);

        Assert.Empty(flow.Identity.Names);
        Assert.Equal([(RecordingPersonProvisioner.PersonId, IdentityFixtures.AccountId)], flow.People.Linked);
    }

    [Fact]
    public async Task Confirm_refuses_an_invite_sign_up_whose_invite_is_no_longer_live_and_deletes_the_account()
    {
        var (flow, flowId) = await OpenedForInviteeAsync();
        flow.Invitees.MayLink = false;

        var refusal = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Equal(AuthModuleMessages.InvalidSignUpCode, refusal.Message);
        Assert.Empty(flow.People.Linked);
        Assert.Contains("DeleteAccountAsync", flow.Identity.Calls);
        Assert.Equal(0, flow.Flows.Flow?.Attempts);
        Assert.Contains("RefundAsync", flow.Flows.Calls);
    }

    [Fact]
    public async Task The_plain_confirm_does_not_ask_whether_an_invite_is_still_live()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Invitees.MayLink = false;

        await flow.Registrations.ConfirmAsync(flowId, Code, Cancellation);

        Assert.Single(flow.People.Linked);
        Assert.DoesNotContain("DeleteAccountAsync", flow.Identity.Calls);
    }

    [Fact]
    public async Task The_funnel_confirm_does_not_ask_whether_an_invite_is_still_live()
    {
        var (flow, flowId) = await OpenedForOnboardingAsync();
        flow.Invitees.MayLink = false;

        await flow.Registrations.ConfirmForOnboardingAsync(flowId, Code, Cancellation);

        Assert.Equal([(PersonId, IdentityFixtures.AccountId)], flow.People.Linked);
        Assert.DoesNotContain("DeleteAccountAsync", flow.Identity.Calls);
    }

    [Fact]
    public async Task A_confirm_that_cannot_link_deletes_the_account_and_keeps_the_person_row()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.People.LinkFailure = new ConflictException("the row already carries an account");

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Contains("DeleteAccountAsync", flow.Identity.Calls);
        Assert.Equal([IdentityFixtures.AccountId], flow.People.Unlinked);
        Assert.Single(flow.People.Created);
    }

    [Fact]
    public async Task A_confirm_that_cannot_spend_the_flow_deletes_the_account_too()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Flows.ConsumeFailure = new InternalErrorException("the flow write was refused");

        await Assert.ThrowsAsync<InternalErrorException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Contains("DeleteAccountAsync", flow.Identity.Calls);
    }

    [Fact]
    public async Task A_rollback_detaches_the_person_before_it_deletes_the_account()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.People.LinkFailure = new ConflictException("the row already carries an account");

        // Read at the detach, because counting afterwards passes in either order.
        var deletesBeforeTheDetach = -1;
        flow.People.WhenUnlinked = () => deletesBeforeTheDetach = flow.Identity.Calls.Count;

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Equal(0, deletesBeforeTheDetach);
        Assert.NotEmpty(flow.People.Unlinked);
        Assert.Equal(["DeleteAccountAsync"], flow.Identity.Calls);
    }

    // The account exists before the grant names it, so the address is the only handle to delete it by.
    [Fact]
    public async Task A_grant_that_fails_deletes_the_account_the_address_names()
    {
        var (flow, flowId) = await OpenedAsync();
        var stranded = Guid.NewGuid();
        flow.Identity.FoundAccount = stranded;
        flow.Registrar.FailingCall = "CompleteAsync";
        flow.Registrar.Failure = new IdentityFailure(400, "invalid_grant");

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Equal([Email], flow.Identity.Lookups);
        Assert.Equal(["FindAccountAsync", "DeleteAccountAsync"], flow.Identity.Calls);
        Assert.Null(flow.Flows.Flow);
        Assert.Single(flow.People.Created);
    }

    // Proves the compensation above is tied to the grant step, not to any refusal.
    [Fact]
    public async Task A_refused_code_looks_up_no_account_and_leaves_the_flow_open()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Identity.FoundAccount = Guid.NewGuid();
        flow.Registrar.FailingCall = "CompleteAsync";
        flow.Registrar.CodeRefused = true;
        flow.Registrar.Failure = new IdentityFailure(400, "invalid_oob_value");

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Empty(flow.Identity.Calls);
        Assert.Equal(1, flow.Flows.Flow?.Attempts);
    }

    [Fact]
    public async Task An_outage_at_the_grant_deletes_the_account_before_it_escalates()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Identity.FoundAccount = Guid.NewGuid();
        flow.Registrar.FailingCall = "CompleteAsync";
        flow.Registrar.Failure = new IdentityFailure(503, null);

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Contains("DeleteAccountAsync", flow.Identity.Calls);
        Assert.Null(flow.Flows.Flow);
    }

    // A null lookup is also a lagging index, so a retry could not be promised anything.
    [Fact]
    public async Task A_grant_that_fails_spends_the_flow_even_where_no_account_is_found()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Registrar.FailingCall = "CompleteAsync";
        flow.Registrar.Failure = new IdentityFailure(400, "invalid_grant");

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Equal(["FindAccountAsync"], flow.Identity.Calls);
        Assert.Null(flow.Flows.Flow);
    }

    [Fact]
    public async Task A_lookup_the_directory_refuses_is_reported_and_still_spends_the_flow()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Identity.FailingCall = "FindAccountAsync";
        flow.Identity.Failure = new IdentityFailure(403, "Authorization_RequestDenied");
        flow.Registrar.FailingCall = "CompleteAsync";
        flow.Registrar.Failure = new IdentityFailure(400, "invalid_grant");

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Contains(
            flow.Issues.Captured,
            issue => issue.IsError && issue.Message == AuthModuleMessages.AbandonLookupFailed);
        Assert.Null(flow.Flows.Flow);
    }

    [Fact]
    public async Task A_registration_that_completes_without_a_session_is_a_500()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Registrar.WithoutSession = true;

        await Assert.ThrowsAsync<InternalErrorException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        Assert.Empty(flow.People.Linked);
    }

    [Fact]
    public async Task Resend_presents_the_handle_the_flow_holds_and_stores_the_one_it_gets_back()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Flows.Flow = flow.Flows.Flow! with { ContinuationToken = "the-stored-handle" };

        await flow.Registrations.ResendCodeAsync(flowId, Cancellation);

        Assert.Equal(["the-stored-handle"], flow.Registrar.Presented);
        Assert.Equal(ScriptedIdentityRegistration.IssuedContinuationToken, flow.Flows.Flow?.ContinuationToken);
    }

    [Fact]
    public async Task Resend_charges_no_attempt_and_leaves_the_expiry_where_it_was()
    {
        var (flow, flowId) = await OpenedAsync();
        var expiry = flow.Flows.Flow!.ExpiresAt;

        await flow.Registrations.ResendCodeAsync(flowId, Cancellation);

        Assert.Equal(0, flow.Flows.Flow?.Attempts);
        Assert.Equal(expiry, flow.Flows.Flow?.ExpiresAt);
    }

    [Fact]
    public async Task Resend_refuses_a_flow_id_that_names_nothing()
    {
        var flow = new AuthFlow();

        var refusal = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ResendCodeAsync(Guid.NewGuid(), Cancellation));

        Assert.Equal(AuthModuleMessages.InvalidSignUpCode, refusal.Message);
        Assert.Empty(flow.Registrar.Calls);
    }

    [Fact]
    public async Task Resend_refuses_a_flow_that_has_expired()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Flows.Flow = flow.Flows.Flow! with { ExpiresAt = AuthFlow.Now };

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Registrations.ResendCodeAsync(flowId, Cancellation));

        Assert.Empty(flow.Registrar.Presented);
    }

    [Fact]
    public async Task An_outage_on_a_resend_escalates()
    {
        var (flow, flowId) = await OpenedAsync();
        flow.Registrar.FailingCall = "ResendCodeAsync";
        flow.Registrar.Failure = new IdentityFailure(503, null);

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Registrations.ResendCodeAsync(flowId, Cancellation));
    }

    /// <summary>The account is linked and kept, the session issued, and the failure raised as an error.</summary>
    private static void AssertRegisteredDespiteTheName(AuthFlow flow, ConfirmedRegistration confirmed)
    {
        Assert.Equal(IdentityFixtures.AccountId, confirmed.Granted.User.Id);
        Assert.Equal([(RecordingPersonProvisioner.PersonId, IdentityFixtures.AccountId)], flow.People.Linked);
        Assert.DoesNotContain("DeleteAccountAsync", flow.Identity.Calls);
        Assert.Empty(flow.People.Unlinked);

        var issue = Assert.Single(flow.Issues.Captured);
        Assert.True(issue.IsError);
        Assert.Equal(AuthModuleMessages.NamingFailed, issue.Message);
        Assert.Equal<object?>(IdentityFixtures.AccountId, issue.Context?["accountId"]);
    }

    private static RegistrationContact Contact() => new(Email, "Ada", "Lovelace");

    private static AuthFlow Refusing(string call, string code) =>
        new() { Registrar = { FailingCall = call, Failure = new IdentityFailure(400, code) } };

    /// <summary>A flow with its registration already open.</summary>
    private static async Task<(AuthFlow Flow, Guid FlowId)> OpenedAsync()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Registrations.SignUpAsync(Contact(), Cancellation);

        return (flow, flowId);
    }

    private static async Task<(AuthFlow Flow, Guid FlowId)> OpenedForInviteeAsync()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Registrations.StartForInviteeAsync(PersonId, Contact(), Cancellation);

        return (flow, flowId);
    }

    /// <summary>The same, for the funnel's registration rather than the plain sign-up's.</summary>
    private static async Task<(AuthFlow Flow, Guid FlowId)> OpenedForOnboardingAsync()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Registrations
            .StartForOnboardingAsync(PersonId, Contact(), Cancellation);

        return (flow, flowId);
    }
}
