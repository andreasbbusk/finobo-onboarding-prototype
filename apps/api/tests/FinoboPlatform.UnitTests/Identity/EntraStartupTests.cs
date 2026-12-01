using System.Net;
using FinoboPlatform.Core.Identity;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Infrastructure.Identity;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.UnitTests.Identity;

/// <summary>The native-authentication and directory clients as <c>AddPlatformEntra</c> registers them.</summary>
public sealed class EntraStartupTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // A retried challenge re-mails the code and a continuation token is one-shot, so one request only.
    [Fact]
    public async Task A_tenant_that_never_answers_times_out_once_as_a_statusless_failure()
    {
        var handler = new RecordingHttpHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return RecordingHttpHandler.Response(HttpStatusCode.OK, "{}");
        });

        await using var provider = ProviderFor(handler, TimeSpan.FromMilliseconds(50));

        var refreshed = await provider.GetRequiredService<IIdentityProvider>()
            .RefreshAsync("stubbed-refresh-token", Cancellation)
            .WaitAsync(TimeSpan.FromSeconds(5), Cancellation);

        Assert.Null(refreshed.Failure?.Status);
        Assert.IsType<TimeoutException>(refreshed.Failure?.Cause?.InnerException);
        Assert.Single(handler.Requests);
    }

    // A handler's deadline ends at the headers; HttpClient buffers the body after that.
    [Fact]
    public async Task A_tenant_that_stalls_the_body_times_out_as_a_statusless_failure()
    {
        var handler = new RecordingHttpHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StalledContent() }));

        await using var provider = ProviderFor(handler, TimeSpan.FromMilliseconds(50));

        var refreshed = await provider.GetRequiredService<IIdentityProvider>()
            .RefreshAsync("stubbed-refresh-token", Cancellation)
            .WaitAsync(TimeSpan.FromSeconds(5), Cancellation);

        Assert.Null(refreshed.Failure?.Status);
        Assert.IsType<TimeoutException>(refreshed.Failure?.Cause?.InnerException);
        Assert.Single(handler.Requests);
    }

    // The deadline's own cancellation is an outage; the caller's must still propagate.
    [Fact]
    public async Task A_caller_that_cancels_during_the_body_is_not_reported_as_an_outage()
    {
        var handler = new RecordingHttpHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StalledContent() }));

        await using var provider = ProviderFor(handler, TimeSpan.FromMinutes(1));
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        caller.CancelAfter(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider
            .GetRequiredService<IIdentityProvider>()
            .RefreshAsync("stubbed-refresh-token", caller.Token)
            .WaitAsync(TimeSpan.FromSeconds(5), Cancellation));
    }

    [Theory]
    [InlineData("revoke", "/v1.0/users/{id}/revokeSignInSessions")]
    [InlineData("password", "/v1.0/users/{id}")]
    [InlineData("email", "/v1.0/users/{id}")]
    [InlineData("name", "/v1.0/users/{id}")]
    [InlineData("delete", "/v1.0/users/{id}")]
    public async Task A_directory_call_to_one_account_names_its_id_in_the_path_its_span_shows(string call, string template)
    {
        var accountId = Guid.Parse("6a3f5c21-0c8e-4a2d-9f4b-6b1e5b6d2f77");
        var graphFinalHandler = RecordingHttpHandler.Answering(HttpStatusCode.OK, """{"value":true}""");
        await using var provider = new ServiceCollection()
            .AddPlatformEntra(Options(TimeSpan.FromSeconds(5)), () => new ScriptedCredential("token"), graphFinalHandler)
            .BuildServiceProvider();
        var directory = provider.GetRequiredService<IIdentityAdministration>();

        var answered = await (call switch
        {
            "revoke" => directory.RevokeSessionsAsync(accountId, Cancellation),
            "password" => directory.SetPasswordAsync(accountId, "Correct-Horse-1", Cancellation),
            "email" => directory.SetEmailAsync(accountId, "ny@finobo.dk", Cancellation),
            "name" => directory.SetNameAsync(accountId, new AccountName("Ada", "Lovelace"), Cancellation),
            _ => directory.DeleteAccountAsync(accountId, Cancellation),
        });

        Assert.True(answered.IsSuccess);
        Assert.Equal($"https://graph.microsoft.com{template}", Assert.Single(graphFinalHandler.Requests).SpanUrl);
    }

    private static ServiceProvider ProviderFor(RecordingHttpHandler handler, TimeSpan timeout)
    {
        var services = new ServiceCollection().AddPlatformEntra(Options(timeout));
        services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() => handler));

        return services.BuildServiceProvider();
    }

    private static EntraOptions Options(TimeSpan timeout)
    {
        var stub = NativeAuthenticationStub.Options;

        return new EntraOptions
        {
            Instance = stub.Instance,
            TenantId = stub.TenantId,
            ClientId = stub.ClientId,
            Domain = stub.Domain,
            NativeClientId = stub.NativeClientId,
            NativeAuthenticationTimeout = timeout,
        };
    }
}
