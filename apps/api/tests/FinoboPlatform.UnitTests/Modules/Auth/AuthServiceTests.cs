using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Auth;

/// <summary>The auth service one layer below HTTP: provider calls, refusal mapping and provisioning.</summary>
public sealed class AuthServiceTests
{
    private const string Email = "kunde@finobo.dk";
    private const string Password = "hemmeligt-kodeord";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Log_in_exchanges_the_credentials_and_captures_the_funnel_event()
    {
        var flow = new AuthFlow();

        var granted = await flow.Service.LogInAsync(Email, Password, Cancellation);

        Assert.Equal(IdentityFixtures.AccountId, granted.User.Id);
        Assert.Equal(IdentityFixtures.AccessToken, granted.Session?.AccessToken);
        var captured = Assert.Single(flow.Analytics.Captured);
        Assert.Equal(AnalyticsEvent.AuthLoggedIn, captured.Name);
        Assert.Equal(IdentityFixtures.AccountId.ToString(), captured.DistinctId);
        Assert.Equal("password", captured.Properties?["method"]);
    }

    [Fact]
    public async Task Log_in_provisions_the_person_before_the_funnel_event()
    {
        var flow = new AuthFlow();

        await flow.Service.LogInAsync(Email, Password, Cancellation);

        var provisioned = Assert.Single(flow.People.Provisioned);
        Assert.Equal(IdentityFixtures.AccountId, provisioned.AuthUserId);
        Assert.Equal(Email, provisioned.Contact.Email);
        Assert.Null(provisioned.FirstName);
    }

    [Fact]
    public async Task Log_in_maps_refused_credentials_to_401_without_capturing_anything()
    {
        var flow = new AuthFlow
        {
            Identity = { Failure = new IdentityFailure(400, IdentityErrorCodes.InvalidCredentials) },
        };

        await Assert.ThrowsAsync<UnauthorizedException>(
            () => flow.Service.LogInAsync(Email, Password, Cancellation));

        Assert.Empty(flow.Analytics.Captured);
        Assert.Empty(flow.People.Provisioned);
    }

    [Fact]
    public async Task Log_in_escalates_an_outage_ahead_of_its_own_401()
    {
        var flow = new AuthFlow { Identity = { Failure = new IdentityFailure(503, null) } };

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Service.LogInAsync(Email, Password, Cancellation));
    }

    [Fact]
    public async Task Refresh_answers_a_fresh_session_and_provisions_nothing()
    {
        var flow = new AuthFlow();

        var granted = await flow.Service.RefreshAsync("a-refresh-token", Cancellation);

        Assert.Equal(IdentityFixtures.AccessToken, granted.Session?.AccessToken);
        Assert.Empty(flow.People.Provisioned);
    }

    [Fact]
    public async Task Signing_out_all_that_the_provider_refuses_is_a_500_rather_than_a_silent_204()
    {
        var flow = new AuthFlow { Identity = { Failure = new IdentityFailure(400, null) } };

        await Assert.ThrowsAsync<InternalErrorException>(
            () => flow.Service.SignOutAllAsync(IdentityFixtures.AccountId, Cancellation));
    }

    [Fact]
    public async Task Signing_out_all_revokes_every_session_of_the_callers_own_account()
    {
        var flow = new AuthFlow();

        await flow.Service.SignOutAllAsync(IdentityFixtures.AccountId, Cancellation);

        Assert.Equal([IdentityFixtures.AccountId], flow.Identity.Revoked);
    }

    [Fact]
    public async Task Signing_out_all_raises_the_floor_that_refuses_the_tokens_the_revoke_leaves_alive()
    {
        var flow = new AuthFlow();

        await flow.Service.SignOutAllAsync(IdentityFixtures.AccountId, Cancellation);

        var raised = Assert.Single(flow.Floors.Raised);
        Assert.Equal(IdentityFixtures.AccountId, raised.AccountId);
        Assert.Equal(RevocationFloor.From(AuthFlow.Now), raised.Floor);
    }

    [Fact]
    public async Task Signing_out_all_that_the_provider_refuses_raises_no_floor()
    {
        var flow = new AuthFlow { Identity = { Failure = new IdentityFailure(400, null) } };

        await Assert.ThrowsAsync<InternalErrorException>(
            () => flow.Service.SignOutAllAsync(IdentityFixtures.AccountId, Cancellation));

        Assert.Empty(flow.Floors.Raised);
    }

    [Theory]
    [InlineData("sign-in")]
    [InlineData("refresh")]
    [InlineData("sign out all")]
    public async Task An_identity_provider_outage_escalates_on_every_call_that_reaches_it(string call)
    {
        var flow = new AuthFlow { Identity = { Failure = new IdentityFailure(503, null) } };

        await Assert.ThrowsAsync<BadGatewayException>(() => Invoke(flow, call));
    }

    [Theory]
    [InlineData("sign-in")]
    [InlineData("refresh")]
    [InlineData("sign out all")]
    public async Task An_identity_provider_rate_limit_reaches_the_caller_as_a_429(string call)
    {
        var flow = new AuthFlow { Identity = { Failure = new IdentityFailure(429, null) } };

        await Assert.ThrowsAsync<TooManyRequestsException>(() => Invoke(flow, call));
    }

    // A total switch over the names the two theories above use, so a renamed row fails here
    // rather than silently exercising nothing.
    private static Task Invoke(AuthFlow flow, string call) => call switch
    {
        "sign-in" => flow.Service.LogInAsync(Email, Password, Cancellation),
        "refresh" => flow.Service.RefreshAsync("a-refresh-token", Cancellation),
        "sign out all" => flow.Service.SignOutAllAsync(IdentityFixtures.AccountId, Cancellation),
        _ => throw new ArgumentOutOfRangeException(nameof(call), call, "Unmapped auth call."),
    };
}
