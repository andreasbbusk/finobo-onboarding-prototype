using System.Net;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Infrastructure.Identity;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.UnitTests.Identity;

/// <summary>The hand-written password-reset client against a stubbed tenant.</summary>
public sealed class EntraNativePasswordResetClientTests
{
    private const string Email = "kunde@finobo.dk";

    private const string Code = "12345678";

    private const string Password = "Nyt-Kodeord-1";

    private const string StartPath = "resetpassword/v1.0/start";

    private const string ChallengePath = "resetpassword/v1.0/challenge";

    private const string ContinuePath = "resetpassword/v1.0/continue";

    private const string SubmitPath = "resetpassword/v1.0/submit";

    private const string PollPath = "resetpassword/v1.0/poll_completion";

    private static readonly DateTimeOffset Now = new(2026, 9, 10, 18, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_start_walks_start_then_challenge_and_answers_the_handle()
    {
        using var tenant = NativeAuthenticationStub.Polling();

        var opened = await ClientFor(tenant).StartAsync(Email, Cancellation);

        Assert.True(opened.IsSuccess);
        Assert.Equal(NativeAuthenticationStub.ContinuationToken, opened.ContinuationToken);
        Assert.Equal([StartPath, ChallengePath], tenant.Paths);
    }

    // Only the challenge makes the provider mail the code.
    [Fact]
    public async Task A_start_sends_the_address_and_the_challenge_types_on_both_calls()
    {
        using var tenant = NativeAuthenticationStub.Polling();

        await ClientFor(tenant).StartAsync(Email, Cancellation);

        Assert.Equal(Email, Form(tenant.Bodies[0])["username"]);
        Assert.Equal(NativeAuthenticationTransport.ChallengeTypes, Form(tenant.Bodies[0])["challenge_type"]);
        Assert.Equal(
            NativeAuthenticationStub.ContinuationToken,
            Form(tenant.Bodies[1])["continuation_token"]);
    }

    // Unmasked, because the classifier reads the provider's code.
    [Fact]
    public async Task A_start_the_provider_refuses_reports_the_refusal_it_made()
    {
        using var tenant = NativeAuthenticationStub.Refusing(
            StartPath, HttpStatusCode.BadRequest, "user_not_found");

        var opened = await ClientFor(tenant).StartAsync(Email, Cancellation);

        Assert.False(opened.IsSuccess);
        Assert.Equal(400, opened.Failure?.Status);
        Assert.Equal("user_not_found", opened.Failure?.Code);
        Assert.Equal([StartPath], tenant.Paths);
    }

    [Fact]
    public async Task A_code_step_sends_the_code_as_the_out_of_band_grant()
    {
        using var tenant = NativeAuthenticationStub.Polling();

        var proved = await ClientFor(tenant).RedeemCodeAsync("a-handle", Code, Cancellation);

        Assert.True(proved.IsSuccess);
        Assert.Equal([ContinuePath], tenant.Paths);
        Assert.Equal("oob", Form(tenant.Bodies[0])["grant_type"]);
        Assert.Equal(Code, Form(tenant.Bodies[0])["oob"]);
        Assert.Equal("a-handle", Form(tenant.Bodies[0])["continuation_token"]);
    }

    // The stored handle is spent either way, so a retry needs the one the refusal carried.
    [Fact]
    public async Task A_refused_code_step_keeps_the_handle_the_refusal_carried()
    {
        using var tenant = NativeAuthenticationStub.RefusingWithAHandle(
            ContinuePath, HttpStatusCode.BadRequest, "invalid_grant");

        var proved = await ClientFor(tenant).RedeemCodeAsync("a-handle", Code, Cancellation);

        Assert.False(proved.IsSuccess);
        Assert.Equal(NativeAuthenticationStub.ContinuationToken, proved.ContinuationToken);
    }

    [Fact]
    public async Task A_submit_sends_the_new_password_and_then_polls_for_completion()
    {
        using var tenant = NativeAuthenticationStub.Polling();

        var written = await ClientFor(tenant).SubmitPasswordAsync("a-handle", Password, Cancellation);

        Assert.True(written.IsSuccess);
        Assert.Equal([SubmitPath, PollPath], tenant.Paths);
        Assert.Equal(Password, Form(tenant.Bodies[0])["new_password"]);
    }

    [Fact]
    public async Task A_submit_keeps_polling_while_the_provider_is_still_working()
    {
        using var tenant = NativeAuthenticationStub.Polling("in_progress", "not_started", "succeeded");
        var client = ClientFor(tenant, new ElapsingClock(Now));

        var written = await client.SubmitPasswordAsync("a-handle", Password, Cancellation);

        Assert.True(written.IsSuccess);
        Assert.Equal([SubmitPath, PollPath, PollPath, PollPath], tenant.Paths);

        // The first poll carries the submit's handle, the second the one the first poll
        // answered: the provider rotates it, and a poll presenting the spent one is refused.
        Assert.Equal(NativeAuthenticationStub.ContinuationToken, Form(tenant.Bodies[1])["continuation_token"]);
        Assert.Equal(
            NativeAuthenticationStub.ContinuationAfterPoll(1),
            Form(tenant.Bodies[2])["continuation_token"]);
    }

    [Fact]
    public async Task A_completion_the_provider_reports_as_failed_is_a_client_side_refusal()
    {
        using var tenant = NativeAuthenticationStub.Polling("failed");

        var written = await ClientFor(tenant).SubmitPasswordAsync("a-handle", Password, Cancellation);

        Assert.False(written.IsSuccess);
        Assert.Equal(400, written.Failure?.Status);
        Assert.True(IdentityFailureClassifier.IsClientError(written.Failure!));
    }

    // Whether the password changed is unknown, so the classifier must escalate rather than claim either.
    [Fact]
    public async Task A_completion_that_never_arrives_is_reported_as_no_answer_at_all()
    {
        using var tenant = NativeAuthenticationStub.Polling("in_progress");

        // A clock its own waits move, so the bounded poll costs no real time.
        var client = ClientFor(tenant, new ElapsingClock(Now));

        var written = await client.SubmitPasswordAsync("a-handle", Password, Cancellation);

        Assert.False(written.IsSuccess);
        Assert.Null(written.Failure?.Status);
        Assert.False(IdentityFailureClassifier.IsClientError(written.Failure!));

        Assert.InRange(tenant.Paths.Count(path => path == PollPath), 2, 60);
    }

    [Fact]
    public async Task A_provider_that_cannot_be_reached_is_a_statusless_failure_on_every_step()
    {
        using var tenant = NativeAuthenticationStub.Unreachable();
        var client = ClientFor(tenant);

        var opened = await client.StartAsync(Email, Cancellation);
        var proved = await client.RedeemCodeAsync("a-handle", Code, Cancellation);
        var written = await client.SubmitPasswordAsync("a-handle", Password, Cancellation);

        Assert.All(
            [opened.Failure, proved.Failure, written.Failure],
            failure => Assert.Null(failure?.Status));
    }

    [Fact]
    public async Task Every_call_presents_the_public_client_registration()
    {
        using var tenant = NativeAuthenticationStub.Polling();
        var client = ClientFor(tenant);

        await client.StartAsync(Email, Cancellation);
        await client.RedeemCodeAsync("a-handle", Code, Cancellation);
        await client.SubmitPasswordAsync("a-handle", Password, Cancellation);

        Assert.NotEmpty(tenant.Bodies);
        Assert.All(
            tenant.Bodies,
            body => Assert.Equal(NativeAuthenticationStub.NativeClientId, Form(body)["client_id"]));
    }

    private static EntraNativePasswordResetClient ClientFor(NativeAuthenticationStub tenant) =>
        ClientFor(tenant, TimeProvider.System);

    private static EntraNativePasswordResetClient ClientFor(
        NativeAuthenticationStub tenant,
        TimeProvider clock) =>
        new(tenant.Transport, NativeAuthenticationStub.Options, clock);

    /// <summary>One url-encoded form body, read back as its fields.</summary>
    private static Dictionary<string, string> Form(string body) =>
        body.Split('&')
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(
                pair => Uri.UnescapeDataString(pair[0]),
                pair => Uri.UnescapeDataString(pair[1].Replace('+', ' ')),
                StringComparer.Ordinal);
}
