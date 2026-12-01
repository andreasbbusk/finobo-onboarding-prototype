using System.Net;
using FinoboPlatform.Core.Modules.Address.Provider;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Xunit;
using static FinoboPlatform.UnitTests.Support.Hosts.RaadtilboligTestHost;

namespace FinoboPlatform.UnitTests.Modules.Address;

/// <summary>
/// The Cognito token: fetched once, held, and refetched near expiry. Assertions count fetches,
/// because a holder wrongly registered as scoped still has a cache, an empty one per request, which
/// only <see cref="RaadtilboligTestHost"/>'s fresh scope exposes.
/// </summary>
public sealed class RaadtilboligAccessTokenTests
{
    private const int ManyCalls = 20;

    /// <summary>Bounds the wait for the first caller, so a handler never reached fails instead of hanging the suite.</summary>
    private static readonly TimeSpan ArrivalTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Bounds a fetch that should have hit its deadline, so a hang fails instead of stalling the suite.</summary>
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(5);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task One_token_is_fetched_and_reused_across_many_calls()
    {
        using var host = RaadtilboligTestHost.With(Issuing("token-1", expiresIn: 3600));

        var tokens = new List<string>();
        for (var call = 0; call < ManyCalls; call++)
        {
            tokens.Add(await host.Tokens.GetAsync(Cancellation));
        }

        Assert.Equal(ManyCalls, tokens.Count);
        Assert.All(tokens, token => Assert.Equal("token-1", token));
        Assert.Single(host.Handler.Requests);
    }

    [Fact]
    public async Task Many_searches_cost_one_token_fetch_between_them()
    {
        using var host = RaadtilboligTestHost.With(Scripted("token-1", "[]"));

        for (var call = 0; call < ManyCalls; call++)
        {
            await host.Provider.SearchAsync("njalsgade", Cancellation);
        }

        Assert.Single(host.Handler.Requests, request => IsTokenCall(request));
        Assert.Equal(ManyCalls, host.Handler.Requests.Count(request => !IsTokenCall(request)));
    }

    [Fact]
    public async Task Concurrent_callers_share_one_fetch()
    {
        var arrived = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        using var host = RaadtilboligTestHost.With(new RecordingHttpHandler(async (_, _) =>
        {
            arrived.TrySetResult();
            await release.Task;

            return RecordingHttpHandler.Response(HttpStatusCode.OK, Body("token-1", 3600));
        }));

        var callers = Enumerable.Range(0, 8).Select(_ => host.Tokens.GetAsync(Cancellation)).ToList();
        await arrived.Task.WaitAsync(ArrivalTimeout, Cancellation);
        release.SetResult();
        var tokens = await Task.WhenAll(callers);

        Assert.All(tokens, token => Assert.Equal("token-1", token));
        Assert.Single(host.Handler.Requests);
    }

    [Fact]
    public async Task A_token_is_refetched_once_it_is_within_the_expiry_skew()
    {
        using var host = RaadtilboligTestHost.With(new RecordingHttpHandler((request, _) =>
            Task.FromResult(RecordingHttpHandler.Response(
                HttpStatusCode.OK,
                Body($"token-{request.Attempt + 1}", 3600)))));

        var first = await host.Tokens.GetAsync(Cancellation);
        host.Clock.Advance(TimeSpan.FromSeconds(3600) - TimeSpan.FromSeconds(31));
        var stillFresh = await host.Tokens.GetAsync(Cancellation);
        host.Clock.Advance(TimeSpan.FromSeconds(2));
        var refetched = await host.Tokens.GetAsync(Cancellation);

        Assert.Equal("token-1", first);
        Assert.Equal("token-1", stillFresh);
        Assert.Equal("token-2", refetched);
        Assert.Equal(2, host.Handler.Requests.Count);
    }

    [Fact]
    public async Task A_token_with_no_stated_lifetime_is_held_for_the_fallback()
    {
        using var host = RaadtilboligTestHost.With(
            RecordingHttpHandler.Answering(HttpStatusCode.OK, """{"access_token":"token-1"}"""));

        await host.Tokens.GetAsync(Cancellation);
        host.Clock.Advance(TimeSpan.FromMinutes(59));
        await host.Tokens.GetAsync(Cancellation);
        host.Clock.Advance(TimeSpan.FromMinutes(2));
        await host.Tokens.GetAsync(Cancellation);

        Assert.Equal(2, host.Handler.Requests.Count);
    }

    [Fact]
    public async Task The_credentials_go_out_as_a_client_credentials_form_post()
    {
        using var host = RaadtilboligTestHost.With(Issuing("token-1", expiresIn: 3600));

        await host.Tokens.GetAsync(Cancellation);
        var request = Assert.Single(host.Handler.Requests);

        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(RaadtilboligTestHost.TokenUrl, request.Uri.ToString());
        Assert.Equal(
            "grant_type=client_credentials&client_id=client-id&client_secret=client-secret",
            request.Body);
    }

    [Fact]
    public async Task A_refused_token_call_is_reported_with_its_status()
    {
        using var host = RaadtilboligTestHost.With(
            RecordingHttpHandler.Answering(HttpStatusCode.Unauthorized, "unauthorized"));

        var refused = await Assert.ThrowsAsync<RaadtilboligException>(
            () => host.Tokens.GetAsync(Cancellation));

        Assert.Equal(AddressProviderFailureKind.Http, refused.Failure.Kind);
        Assert.Equal(401, refused.Failure.Status);
    }

    [Fact]
    public async Task A_token_body_with_no_token_in_it_is_a_shape_failure()
    {
        using var host = RaadtilboligTestHost.With(RecordingHttpHandler.Answering(
            HttpStatusCode.OK, """{"token":"missing access_token field"}"""));

        var refused = await Assert.ThrowsAsync<RaadtilboligException>(
            () => host.Tokens.GetAsync(Cancellation));

        Assert.Equal(AddressProviderFailureKind.UnexpectedShape, refused.Failure.Kind);
    }

    [Fact]
    public async Task A_token_body_that_is_not_JSON_is_a_body_failure()
    {
        using var host = RaadtilboligTestHost.With(
            RecordingHttpHandler.Answering(HttpStatusCode.OK, "<html>gateway</html>"));

        var refused = await Assert.ThrowsAsync<RaadtilboligException>(
            () => host.Tokens.GetAsync(Cancellation));

        Assert.Equal(AddressProviderFailureKind.InvalidBody, refused.Failure.Kind);
    }

    [Fact]
    public async Task A_failed_fetch_caches_nothing()
    {
        using var host = RaadtilboligTestHost.With(new RecordingHttpHandler((request, _) =>
            Task.FromResult(request.Attempt == 0
                ? RecordingHttpHandler.Response(HttpStatusCode.ServiceUnavailable, "down")
                : RecordingHttpHandler.Response(HttpStatusCode.OK, Body("token-1", 3600)))));

        await Assert.ThrowsAsync<RaadtilboligException>(
            () => host.Tokens.GetAsync(Cancellation).WaitAsync(Guard, Cancellation));

        Assert.Equal("token-1", await host.Tokens.GetAsync(Cancellation).WaitAsync(Guard, Cancellation));
        Assert.Equal(2, host.Handler.Requests.Count);
    }

    [Fact]
    public async Task An_unconfigured_integration_fails_before_it_reaches_the_socket()
    {
        using var host = RaadtilboligTestHost.With(
            Issuing("token-1", expiresIn: 3600),
            configure: options => options.CognitoClientSecret = null);

        var refused = await Assert.ThrowsAsync<RaadtilboligException>(
            () => host.Tokens.GetAsync(Cancellation));

        Assert.Equal(AddressProviderFailureKind.NotConfigured, refused.Failure.Kind);
        Assert.Empty(host.Handler.Requests);
    }

    [Fact]
    public async Task The_token_call_is_not_retried()
    {
        using var host = RaadtilboligTestHost.With(
            RecordingHttpHandler.Answering(HttpStatusCode.ServiceUnavailable, "down"));

        await Assert.ThrowsAsync<RaadtilboligException>(() => host.Tokens.GetAsync(Cancellation));

        Assert.Single(host.Handler.Requests);
    }

    // The stall comes after the headers, which only HttpClient.Timeout still covers.
    [Fact]
    public async Task A_token_call_that_stalls_the_body_is_a_timeout()
    {
        using var host = RaadtilboligTestHost.With(
            new RecordingHttpHandler((_, _) => Task.FromResult(RecordingHttpHandler.StalledBody())),
            configure: options => options.TokenTimeout = TimeSpan.FromMilliseconds(50));

        var refused = await Assert.ThrowsAsync<RaadtilboligException>(
            () => host.Tokens.GetAsync(Cancellation).WaitAsync(Guard, Cancellation));

        Assert.Equal(AddressProviderFailureKind.Timeout, refused.Failure.Kind);
    }

    [Fact]
    public async Task A_stalled_token_call_releases_the_gate_to_the_next_caller_at_its_deadline()
    {
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var host = RaadtilboligTestHost.With(
            new RecordingHttpHandler((request, _) =>
            {
                arrived.TrySetResult();

                return Task.FromResult(request.Attempt == 0
                    ? RecordingHttpHandler.StalledBody()
                    : RecordingHttpHandler.Response(HttpStatusCode.OK, Body("token-1", 3600)));
            }),
            configure: options => options.TokenTimeout = TimeSpan.FromMilliseconds(200));

        var stalled = host.Tokens.GetAsync(Cancellation);
        await arrived.Task.WaitAsync(ArrivalTimeout, Cancellation);
        var queued = host.Tokens.GetAsync(Cancellation);

        await Assert.ThrowsAsync<RaadtilboligException>(() => stalled.WaitAsync(Guard, Cancellation));
        Assert.Equal("token-1", await queued.WaitAsync(Guard, Cancellation));
    }

    [Fact]
    public async Task A_caller_that_cancels_during_the_token_body_is_not_reported_as_an_outage()
    {
        using var host = RaadtilboligTestHost.With(
            new RecordingHttpHandler((_, _) => Task.FromResult(RecordingHttpHandler.StalledBody())),
            configure: options => options.TokenTimeout = TimeSpan.FromMinutes(1));
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        caller.CancelAfter(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.Tokens.GetAsync(caller.Token).WaitAsync(Guard, Cancellation));
    }

    private static string Body(string token, int? expiresIn) =>
        expiresIn is { } seconds
            ? $$"""{"access_token":"{{token}}","expires_in":{{seconds}}}"""
            : $$"""{"access_token":"{{token}}"}""";

    private static RecordingHttpHandler Issuing(string token, int? expiresIn) =>
        RecordingHttpHandler.Answering(HttpStatusCode.OK, Body(token, expiresIn));

    /// <summary>A handler that answers the token call and the address call alike.</summary>
    private static RecordingHttpHandler Scripted(string token, string addressBody) =>
        new((request, _) => Task.FromResult(RecordingHttpHandler.Response(
            HttpStatusCode.OK,
            IsTokenCall(request) ? Body(token, 3600) : addressBody)));
}
