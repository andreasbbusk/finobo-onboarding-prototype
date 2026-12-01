using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Auth;

public sealed class PasswordResetTests
{
    private const string Address = "kunde@finobo.dk";

    private const string Code = "12345678";

    private const string Replacement = "Nyt-Kodeord-1";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Start_opens_the_flow_at_the_provider_and_stores_the_handle_it_answered_with()
    {
        var flow = new AuthFlow();

        var flowId = await flow.Resets.StartAsync(Address, Cancellation);

        Assert.Equal(Address, flow.Resetter.Started);
        var stored = flow.ResetFlows.Flow;
        Assert.Equal(flowId, stored?.Id);
        Assert.Equal(ScriptedIdentityPasswordReset.IssuedContinuationToken, stored?.ContinuationToken);
        Assert.Equal(ScriptedPersonAccountLookup.PersonId, stored?.PersonId);
        Assert.Equal(Address, stored?.Address);
        Assert.Equal(AuthFlow.Now + PasswordResetPolicy.FlowTtl, stored?.ExpiresAt);
    }

    // Literals, because the other tests compare these constants against themselves.
    [Fact]
    public void An_open_reset_stays_redeemable_for_fifteen_minutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(15), PasswordResetPolicy.FlowTtl);
    }

    [Fact]
    public void A_reset_takes_five_wrong_codes_before_it_is_spent()
    {
        Assert.Equal(5, PasswordResetPolicy.MaxAttempts);
    }

    [Fact]
    public async Task Start_answers_an_id_for_an_address_no_account_holds_and_reaches_no_provider()
    {
        var flow = new AuthFlow();
        flow.Accounts.Registered = null;

        var flowId = await flow.Resets.StartAsync(Address, Cancellation);

        Assert.NotEqual(Guid.Empty, flowId);
        Assert.Empty(flow.Resetter.Calls);
        Assert.Null(flow.ResetFlows.Flow);
    }

    // A reply that varied here would be an enumeration oracle.
    [Fact]
    public async Task Start_answers_an_id_for_an_address_the_provider_refuses_and_stores_nothing()
    {
        var flow = new AuthFlow();
        flow.Resetter.Failure = new IdentityFailure(400, "user_not_found");

        var flowId = await flow.Resets.StartAsync(Address, Cancellation);

        Assert.NotEqual(Guid.Empty, flowId);
        Assert.Null(flow.ResetFlows.Flow);
    }

    [Fact]
    public async Task Start_answers_an_id_where_the_person_row_went_away_before_the_write()
    {
        var flow = new AuthFlow();
        flow.ResetFlows.HasPerson = false;

        var flowId = await flow.Resets.StartAsync(Address, Cancellation);

        Assert.NotEqual(Guid.Empty, flowId);
        Assert.Null(flow.ResetFlows.Flow);
    }

    [Fact]
    public async Task Start_answers_an_id_where_the_provider_accepted_without_a_handle()
    {
        var flow = new AuthFlow();
        flow.Resetter.WithoutHandle = true;

        var flowId = await flow.Resets.StartAsync(Address, Cancellation);

        Assert.NotEqual(Guid.Empty, flowId);
        Assert.Null(flow.ResetFlows.Flow);
    }

    // An outage is address-independent, so escalating it discloses nothing.
    [Theory]
    [InlineData(503, typeof(BadGatewayException))]
    [InlineData(429, typeof(TooManyRequestsException))]
    public async Task Start_escalates_what_is_not_the_callers_own_fault(int status, Type expected)
    {
        var flow = new AuthFlow();
        flow.Resetter.Failure = new IdentityFailure(status, null);

        var refused = await Record.ExceptionAsync(() => flow.Resets.StartAsync(Address, Cancellation));

        Assert.IsType(expected, refused);
    }

    // One sequence, because per-seam lists accept either ordering. A revoke before the code lets
    // anyone sign a stranger out; after the write it refuses the new password for minutes.
    [Fact]
    public async Task Confirm_revokes_after_the_code_writes_the_password_then_the_floor_then_signs_in()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);

        await flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation);

        Assert.Equal(
            [
                "StartAsync",
                "RedeemCodeAsync",
                "RevokeSessionsAsync",
                "SubmitPasswordAsync",
                "RaiseFloorAsync",
                "SignInWithPasswordAsync",
            ],
            flow.Journal.Calls);
    }

    [Fact]
    public async Task Confirm_answers_the_session_the_new_password_signed_the_caller_in_with()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);

        var granted = await flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation);

        Assert.Equal(IdentityFixtures.AccountId, granted.User.Id);
        Assert.Equal(IdentityFixtures.AccessToken, granted.Session?.AccessToken);
        Assert.Equal(Code, Assert.Single(flow.Resetter.Codes));
        Assert.Equal(Replacement, Assert.Single(flow.Resetter.Passwords));
        Assert.Equal((Address, Replacement), Assert.Single(flow.Identity.SignIns));
        Assert.Equal(IdentityFixtures.AccountId, Assert.Single(flow.Identity.Revoked));
    }

    [Fact]
    public async Task Confirm_presents_the_handle_each_answer_carried_forward()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.ResetFlows.Flow = flow.ResetFlows.Flow! with { ContinuationToken = "the-stored-handle" };

        await flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation);

        Assert.Equal(
            ["the-stored-handle", ScriptedIdentityPasswordReset.IssuedContinuationToken],
            flow.Resetter.Presented);
    }

    // Truncated to a whole second, so it does not refuse a token issued in the same second.
    [Fact]
    public async Task Confirm_raises_the_floor_at_the_instant_that_spares_the_session_it_issues()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);

        await flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation);

        var raised = Assert.Single(flow.Floors.Raised);
        Assert.Equal(IdentityFixtures.AccountId, raised.AccountId);
        Assert.Equal(RevocationFloor.From(AuthFlow.Now), raised.Floor);
        Assert.False(RevocationFloor.Refuses(raised.Floor, AuthFlow.Now - RevocationFloor.IssuanceBackdate));
    }

    [Fact]
    public async Task Confirm_spends_the_flow()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);

        await flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation);

        Assert.Null(flow.ResetFlows.Flow);
    }

    [Fact]
    public async Task Confirm_answers_one_refusal_for_a_wrong_code_and_for_a_flow_that_is_not_there()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.Resetter.Failure = new IdentityFailure(400, "invalid_grant");
        flow.Resetter.FailingCall = "RedeemCodeAsync";

        var wrongCode = await Refusal(flow, flowId);
        var unknownFlow = await Refusal(flow, Guid.NewGuid());

        Assert.Equal(AuthModuleMessages.InvalidPasswordResetCode, wrongCode.Message);
        Assert.Equal(wrongCode.Message, unknownFlow.Message);
    }

    [Fact]
    public async Task Confirm_charges_the_attempt_a_wrong_code_costs_and_revokes_nothing()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.Resetter.Failure = new IdentityFailure(400, "invalid_grant");
        flow.Resetter.FailingCall = "RedeemCodeAsync";

        await Refusal(flow, flowId);

        Assert.Equal(1, flow.ResetFlows.Flow?.Attempts);
        Assert.Empty(flow.Identity.Revoked);
    }

    [Fact]
    public async Task Confirm_refunds_the_attempt_when_the_provider_is_down_at_the_code_step()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.Resetter.Failure = new IdentityFailure(503, null);
        flow.Resetter.FailingCall = "RedeemCodeAsync";

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation));

        Assert.Equal(0, flow.ResetFlows.Flow?.Attempts);
    }

    [Fact]
    public async Task Confirm_refunds_the_attempt_when_the_provider_rate_limits_the_code_step()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.Resetter.Failure = new IdentityFailure(429, null);
        flow.Resetter.FailingCall = "RedeemCodeAsync";

        await Assert.ThrowsAsync<TooManyRequestsException>(
            () => flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation));

        Assert.Equal(0, flow.ResetFlows.Flow?.Attempts);
    }

    [Fact]
    public async Task Confirm_refunds_the_attempt_when_the_address_now_names_another_person()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.Accounts.Registered = new RegisteredPerson(Guid.NewGuid(), Guid.NewGuid());

        await Refusal(flow, flowId);

        Assert.Equal(0, flow.ResetFlows.Flow?.Attempts);
    }

    [Fact]
    public async Task Confirm_consumes_the_flow_without_a_refund_for_a_code_the_provider_accepted()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);

        await flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation);

        Assert.Null(flow.ResetFlows.Flow);
        Assert.DoesNotContain("RefundAsync", flow.ResetFlows.Calls);
    }

    [Fact]
    public async Task Confirm_stops_accepting_a_flow_once_its_attempts_are_spent()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.ResetFlows.Flow = flow.ResetFlows.Flow! with { Attempts = PasswordResetPolicy.MaxAttempts };

        await Refusal(flow, flowId);

        Assert.Equal(["StartAsync"], flow.Resetter.Calls);
    }

    [Fact]
    public async Task Confirm_stops_accepting_a_flow_once_its_window_has_closed()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.ResetFlows.Flow = flow.ResetFlows.Flow! with { ExpiresAt = AuthFlow.Now };

        await Refusal(flow, flowId);

        Assert.Equal(["StartAsync"], flow.Resetter.Calls);
    }

    // The revoke and the floor must land on the account the provider writes to.
    [Fact]
    public async Task Confirm_refuses_a_flow_whose_address_now_names_another_person()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.Accounts.Registered = new RegisteredPerson(Guid.NewGuid(), Guid.NewGuid());

        await Refusal(flow, flowId);

        Assert.Equal(["StartAsync"], flow.Resetter.Calls);
        Assert.Empty(flow.Identity.Revoked);
    }

    [Fact]
    public async Task Confirm_refuses_a_flow_whose_address_no_longer_has_an_account()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.Accounts.Registered = null;

        await Refusal(flow, flowId);

        Assert.Empty(flow.Identity.Revoked);
    }

    [Fact]
    public async Task A_refused_revoke_leaves_the_password_unwritten()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.Identity.Failure = new IdentityFailure(400, "invalid_request");
        flow.Identity.FailingCall = "RevokeSessionsAsync";

        await Assert.ThrowsAsync<InternalErrorException>(
            () => flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation));

        Assert.Empty(flow.Resetter.Passwords);
        Assert.Empty(flow.Floors.Raised);
    }

    // Spent because the provider may refuse a pre-code handle after a successful `continue`.
    [Theory]
    [InlineData("RevokeSessionsAsync")]
    [InlineData("SignInWithPasswordAsync")]
    public async Task A_confirm_that_fails_past_the_code_spends_the_flow(string call)
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.Identity.Failure = new IdentityFailure(400, "invalid_request");
        flow.Identity.FailingCall = call;

        await Assert.ThrowsAnyAsync<AppException>(
            () => flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation));

        Assert.Null(flow.ResetFlows.Flow);
    }

    [Fact]
    public async Task A_retry_after_a_failure_past_the_code_is_refused_rather_than_replayed()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.Identity.Failure = new IdentityFailure(400, "invalid_request");
        flow.Identity.FailingCall = "RevokeSessionsAsync";

        await Assert.ThrowsAsync<InternalErrorException>(
            () => flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation));

        flow.Identity.Failure = null;
        flow.Identity.FailingCall = null;
        var retried = await Refusal(flow, flowId);

        Assert.Equal(AuthModuleMessages.InvalidPasswordResetCode, retried.Message);
        Assert.Equal(["StartAsync", "RedeemCodeAsync"], flow.Resetter.Calls);
    }

    // The provider's banned-password list is not published, so the request contract cannot catch this.
    [Fact]
    public async Task A_password_the_provider_refuses_ends_the_sessions_and_says_it_did_not_change()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.Resetter.Failure = new IdentityFailure(400, "invalid_grant");
        flow.Resetter.FailingCall = "SubmitPasswordAsync";

        var refused = await Assert.ThrowsAsync<UnauthorizedException>(
            () => flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation));

        Assert.Equal(new PasswordChangeOutcome(PasswordChanged: false), refused.Details);
        Assert.NotEmpty(flow.Identity.Revoked);
        Assert.Empty(flow.Floors.Raised);

        Assert.Null(flow.ResetFlows.Flow);
    }

    [Fact]
    public async Task A_refused_floor_leaves_the_password_changed_and_no_session_issued()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.Floors.Failure = new InternalErrorException(PersonIdentityMessages.RevocationFloorFailed);

        await Assert.ThrowsAsync<InternalErrorException>(
            () => flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation));

        Assert.Equal(Replacement, Assert.Single(flow.Resetter.Passwords));
        Assert.Empty(flow.Identity.SignIns);
        Assert.Null(flow.ResetFlows.Flow);
    }

    [Fact]
    public async Task A_refused_sign_in_says_the_password_did_change()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.Identity.Failure = new IdentityFailure(400, IdentityErrorCodes.InvalidCredentials);
        flow.Identity.FailingCall = "SignInWithPasswordAsync";

        var refused = await Assert.ThrowsAsync<UnauthorizedException>(
            () => flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation));

        Assert.Equal(new PasswordChangeOutcome(PasswordChanged: true), refused.Details);
        Assert.NotEmpty(flow.Floors.Raised);
    }

    [Theory]
    [InlineData("RedeemCodeAsync")]
    [InlineData("SubmitPasswordAsync")]
    public async Task Confirm_escalates_a_provider_outage_at_every_step_that_reaches_it(string call)
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.Resetter.Failure = new IdentityFailure(503, null);
        flow.Resetter.FailingCall = call;

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation));
    }

    private static async Task<BadRequestException> Refusal(AuthFlow flow, Guid flowId) =>
        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation));
}
