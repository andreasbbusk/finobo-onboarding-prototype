using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Auth;

public sealed class PasswordRotationTests
{
    private const string Replacement = "a-new-password";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // The exact order: write-before-revoke makes Entra refuse the new password for minutes (D138).
    [Fact]
    public async Task Revokes_every_session_writes_the_password_and_signs_the_caller_in_again()
    {
        var flow = new AuthFlow();

        var granted = await flow.Passwords.RotateAsync(IdentityFixtures.AccountId, Replacement, Cancellation);

        Assert.Equal(
            ["RevokeSessionsAsync", "SetPasswordAsync", "SignInWithPasswordAsync"],
            flow.Identity.Calls);
        Assert.Equal(IdentityFixtures.AccountId, Assert.Single(flow.Identity.Revoked));
        Assert.Equal(IdentityFixtures.Session().AccessToken, granted.Session!.AccessToken);
    }

    [Fact]
    public async Task Signs_in_again_on_the_new_password_and_the_address_the_person_row_holds()
    {
        var flow = new AuthFlow();
        flow.Contact.Contact = new PersonContact("mirrored@finobo.dk", Phone: null);

        await flow.Passwords.RotateAsync(IdentityFixtures.AccountId, Replacement, Cancellation);

        Assert.Equal(Replacement, Assert.Single(flow.Identity.Written));
        Assert.Equal(("mirrored@finobo.dk", Replacement), Assert.Single(flow.Identity.SignIns));
    }

    [Fact]
    public async Task Raises_the_floor_before_it_signs_the_caller_in()
    {
        var flow = new AuthFlow();

        await flow.Passwords.RotateAsync(IdentityFixtures.AccountId, Replacement, Cancellation);

        var raised = Assert.Single(flow.Floors.Raised);
        Assert.Equal(IdentityFixtures.AccountId, raised.AccountId);
        Assert.Equal(RevocationFloor.From(AuthFlow.Now), raised.Floor);
        Assert.False(RevocationFloor.Refuses(raised.Floor, AuthFlow.Now - RevocationFloor.IssuanceBackdate));
    }

    [Fact]
    public async Task Refuses_an_account_with_no_address_before_it_writes_anything()
    {
        var flow = new AuthFlow();
        flow.Contact.Contact = null;

        await Assert.ThrowsAsync<NotFoundException>(
            () => flow.Passwords.RotateAsync(IdentityFixtures.AccountId, Replacement, Cancellation));

        Assert.Empty(flow.Identity.Calls);
        Assert.Empty(flow.Floors.Raised);
    }

    [Fact]
    public async Task A_refused_revoke_leaves_the_account_untouched()
    {
        var flow = new AuthFlow();
        flow.Identity.Failure = new IdentityFailure(400, "invalid_request");
        flow.Identity.FailingCall = "RevokeSessionsAsync";

        var refusal = await Assert.ThrowsAsync<InternalErrorException>(
            () => flow.Passwords.RotateAsync(IdentityFixtures.AccountId, Replacement, Cancellation));

        Assert.Equal("Failed to update password", refusal.Message);
        Assert.Equal(["RevokeSessionsAsync"], flow.Identity.Calls);
        Assert.Empty(flow.Floors.Raised);
    }

    [Fact]
    public async Task A_refused_password_ends_the_sessions_and_says_the_password_is_unchanged()
    {
        var flow = new AuthFlow();
        flow.Identity.Failure = new IdentityFailure(400, "invalid_password");
        flow.Identity.FailingCall = "SetPasswordAsync";

        var refusal = await Assert.ThrowsAsync<UnauthorizedException>(
            () => flow.Passwords.RotateAsync(IdentityFixtures.AccountId, Replacement, Cancellation));

        Assert.Equal("Sign in again with your current password - it was not changed", refusal.Message);
        Assert.Equal(["RevokeSessionsAsync", "SetPasswordAsync"], flow.Identity.Calls);
        Assert.Empty(flow.Floors.Raised);
    }

    [Fact]
    public async Task A_refused_re_sign_in_says_the_password_did_change()
    {
        var flow = new AuthFlow();
        flow.Identity.Failure = new IdentityFailure(400, "invalid_grant");
        flow.Identity.FailingCall = "SignInWithPasswordAsync";

        var refusal = await Assert.ThrowsAsync<UnauthorizedException>(
            () => flow.Passwords.RotateAsync(IdentityFixtures.AccountId, Replacement, Cancellation));

        Assert.Equal("Password updated - sign in again", refusal.Message);
    }

    [Theory]
    [InlineData(503, typeof(BadGatewayException))]
    [InlineData(429, typeof(TooManyRequestsException))]
    public async Task A_provider_outage_escalates_rather_than_reading_as_a_bad_password(int status, Type expected)
    {
        var flow = new AuthFlow();
        flow.Identity.Failure = new IdentityFailure(status, null);

        var failure = await Record.ExceptionAsync(
            () => flow.Passwords.RotateAsync(IdentityFixtures.AccountId, Replacement, Cancellation));

        Assert.IsType(expected, failure);
    }

    [Fact]
    public async Task A_floor_that_cannot_be_written_fails_the_call_rather_than_passing_quietly()
    {
        var flow = new AuthFlow();
        flow.Floors.Failure = new InternalErrorException("the floor could not be written");

        await Assert.ThrowsAsync<InternalErrorException>(
            () => flow.Passwords.RotateAsync(IdentityFixtures.AccountId, Replacement, Cancellation));

        Assert.DoesNotContain("SignInWithPasswordAsync", flow.Identity.Calls);
    }
}
