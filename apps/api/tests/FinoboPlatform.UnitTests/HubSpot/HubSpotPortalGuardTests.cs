using System.Net;
using FinoboPlatform.Infrastructure.HubSpot;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpot;

/// <summary>
/// The portal guard: no call reaches HubSpot until account-info names the configured portal, and every
/// answer that does not is a refusal.
/// </summary>
public sealed class HubSpotPortalGuardTests
{
    private static readonly HubSpotRequest Write = new("contacts.create", HttpMethod.Post, "crm/objects/2026-03/contacts")
    {
        Body = new { properties = new { firstname = "Test" } },
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_first_call_waits_for_hubspot_to_name_the_portal()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.NoContent, string.Empty));

        await host.Transport.SendAsync(Write, Cancellation);

        Assert.Collection(
            host.Handler.Requests,
            check =>
            {
                Assert.Equal(HubSpotTestHost.AccountDetailsUrl, check.Uri.AbsoluteUri);
                Assert.Equal(HttpMethod.Get, check.Method);
                Assert.Equal($"Bearer {HubSpotTestHost.AccessToken}", check.Authorization);
            },
            call => Assert.Equal(HttpMethod.Post, call.Method));
    }

    [Fact]
    public async Task The_portal_is_asked_for_once_per_process()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.NoContent, string.Empty));

        await host.Transport.SendAsync(Write, Cancellation);
        await host.Transport.SendAsync(Write, Cancellation);

        Assert.Equal(1, host.PortalChecks);
        Assert.Equal(2, host.Calls.Count);
    }

    [Fact]
    public async Task Concurrent_first_calls_ask_for_the_portal_once()
    {
        using var release = new SemaphoreSlim(0);
        using var host = HubSpotTestHost.With(new RecordingHttpHandler(async (request, token) =>
        {
            if (request.Uri.AbsoluteUri != HubSpotTestHost.AccountDetailsUrl)
            {
                return RecordingHttpHandler.Response(HttpStatusCode.NoContent, string.Empty);
            }

            await release.WaitAsync(token);

            return RecordingHttpHandler.Response(
                HttpStatusCode.OK,
                HubSpotTestHost.AccountDetails(HubSpotTestHost.PortalId));
        }));

        var calls = Enumerable.Range(0, 4).Select(_ => host.Transport.SendAsync(Write, Cancellation)).ToArray();
        release.Release(4);
        await Task.WhenAll(calls);

        Assert.Equal(1, host.PortalChecks);
        Assert.Equal(4, host.Calls.Count);
    }

    [Fact]
    public async Task A_token_for_another_portal_is_refused_before_the_call_is_sent()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(
            HttpStatusCode.NoContent,
            string.Empty,
            HubSpotTestHost.OtherPortalId));

        var refused = await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync(Write, Cancellation));

        Assert.Equal(HubSpotFailureKind.PortalMismatch, refused.Kind);
        Assert.StartsWith("HubSpot contacts.create failed", refused.Message, StringComparison.Ordinal);
        Assert.Equal(1, host.PortalChecks);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task An_account_answer_with_a_charset_nobody_knows_still_names_the_portal()
    {
        using var host = HubSpotTestHost.With(new RecordingHttpHandler((request, _) =>
        {
            if (request.Uri.AbsoluteUri != HubSpotTestHost.AccountDetailsUrl)
            {
                return Task.FromResult(RecordingHttpHandler.Response(HttpStatusCode.NoContent, string.Empty));
            }

            var details = RecordingHttpHandler.Response(
                HttpStatusCode.OK,
                HubSpotTestHost.AccountDetails(HubSpotTestHost.PortalId));
            details.Content.Headers.ContentType!.CharSet = "bogus-charset";

            return Task.FromResult(details);
        }));

        await host.Transport.SendAsync(Write, Cancellation);

        Assert.Single(host.Calls);
    }

    [Fact]
    public async Task A_configured_portal_with_whitespace_around_it_still_matches()
    {
        using var host = HubSpotTestHost.With(
            HubSpotTestHost.Answering(HttpStatusCode.NoContent, string.Empty),
            options => options.PortalId = $" {HubSpotTestHost.PortalId}\n");

        await host.Transport.SendAsync(Write, Cancellation);

        Assert.Single(host.Calls);
    }

    [Fact]
    public async Task The_portal_check_is_relative_to_an_api_root_with_a_path()
    {
        using var host = HubSpotTestHost.With(
            new RecordingHttpHandler((request, _) => Task.FromResult(
                request.Uri.AbsolutePath.EndsWith(HubSpotPortalGuard.AccountDetailsPath, StringComparison.Ordinal)
                    ? RecordingHttpHandler.Response(HttpStatusCode.OK, HubSpotTestHost.AccountDetails(HubSpotTestHost.PortalId))
                    : RecordingHttpHandler.Response(HttpStatusCode.NoContent, string.Empty))),
            options => options.BaseAddress = new Uri("https://proxy.example/hubspot/"));

        await host.Transport.SendAsync(Write, Cancellation);

        Assert.Equal(
            "https://proxy.example/hubspot/account-info/2026-03/details",
            host.Handler.Requests[0].Uri.AbsoluteUri);
    }

    [Fact]
    public async Task An_endless_account_answer_is_refused_without_reading_past_the_cap()
    {
        var body = new EndlessBody();
        using var host = HubSpotTestHost.With(new RecordingHttpHandler((request, _) => Task.FromResult(
            request.Uri.AbsoluteUri == HubSpotTestHost.AccountDetailsUrl
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) }
                : RecordingHttpHandler.Response(HttpStatusCode.NoContent, string.Empty))));

        var refused = await Assert.ThrowsAsync<HubSpotException>(() =>
            host.Transport.SendAsync(Write, Cancellation).WaitAsync(TimeSpan.FromSeconds(5), Cancellation));

        Assert.Equal(HubSpotFailureKind.InvalidBody, refused.Kind);
        Assert.Equal(HubSpotBoundedBody.MaxBytes + 1, body.BytesRead);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task A_token_for_another_portal_stays_refused_without_asking_again()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(
            HttpStatusCode.NoContent,
            string.Empty,
            HubSpotTestHost.OtherPortalId));

        await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync(Write, Cancellation));
        var refused = await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync(Write, Cancellation));

        Assert.Equal(HubSpotFailureKind.PortalMismatch, refused.Kind);
        Assert.Equal(1, host.PortalChecks);
        Assert.Empty(host.Calls);
    }

    // A service key without the oauth scope cannot read account-info, which is exactly the key the
    // guard cannot vouch for.
    [Fact]
    public async Task A_token_that_may_not_read_its_portal_is_refused_before_the_call_is_sent()
    {
        using var host = HubSpotTestHost.With(new RecordingHttpHandler((_, _) => Task.FromResult(
            RecordingHttpHandler.Response(HttpStatusCode.Forbidden, """
                {"status":"error","message":"This app hasn't been granted all required scopes",
                 "category":"MISSING_SCOPES","correlationId":"4a5b6c7d-0000-0000-0000-000000000000"}
                """))));

        var refused = await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync(Write, Cancellation));

        Assert.Equal(HubSpotFailureKind.PortalUnverified, refused.Kind);
        Assert.Equal(403, refused.Status);
        Assert.Equal("MISSING_SCOPES", refused.Category);
        Assert.Empty(host.Calls);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"portalId":null}""")]
    [InlineData("<html>gateway</html>")]
    public async Task An_account_answer_that_names_no_portal_is_refused(string body)
    {
        using var host = HubSpotTestHost.With(new RecordingHttpHandler((_, _) =>
            Task.FromResult(RecordingHttpHandler.Response(HttpStatusCode.OK, body))));

        var refused = await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync(Write, Cancellation));

        Assert.Equal(HubSpotFailureKind.PortalUnverified, refused.Kind);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task A_portal_check_that_failed_is_asked_again_on_the_next_call()
    {
        var down = true;
        using var host = HubSpotTestHost.With(new RecordingHttpHandler((request, _) => Task.FromResult(
            request.Uri.AbsoluteUri != HubSpotTestHost.AccountDetailsUrl
                ? RecordingHttpHandler.Response(HttpStatusCode.NoContent, string.Empty)
                : down
                    ? RecordingHttpHandler.Response(HttpStatusCode.ServiceUnavailable, "down")
                    : RecordingHttpHandler.Response(HttpStatusCode.OK, HubSpotTestHost.AccountDetails(HubSpotTestHost.PortalId)))));

        var refused = await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync(Write, Cancellation));
        down = false;
        await host.Transport.SendAsync(Write, Cancellation);

        Assert.Equal(HubSpotFailureKind.PortalUnverified, refused.Kind);
        Assert.Equal(503, refused.Status);
        Assert.Equal(3, host.PortalChecks);
        Assert.Single(host.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task No_configured_portal_refuses_every_call_without_asking_hubspot(string? portalId)
    {
        using var host = HubSpotTestHost.With(
            HubSpotTestHost.Answering(HttpStatusCode.NoContent, string.Empty),
            options => options.PortalId = portalId);

        var refused = await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync(Write, Cancellation));

        Assert.Equal(HubSpotFailureKind.PortalUnverified, refused.Kind);
        Assert.Empty(host.Handler.Requests);
    }

    [Fact]
    public async Task A_refusal_is_logged_with_its_kind_and_nothing_of_the_other_portal()
    {
        var logger = new RecordingLogger<HubSpotPortalGuard>();
        using var host = HubSpotTestHost.With(
            HubSpotTestHost.Answering(HttpStatusCode.NoContent, string.Empty, HubSpotTestHost.OtherPortalId),
            guardLogger: logger);

        await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync(Write, Cancellation));
        var line = Assert.Single(logger.Entries);

        Assert.Equal(LogLevel.Error, line.Level);
        Assert.Equal(HubSpotFailureKind.PortalMismatch, line.Fields["Kind"]);
        Assert.Equal("contacts.create", line.Fields["Operation"]);
        Assert.DoesNotContain(HubSpotTestHost.OtherPortalId, line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(
            HubSpotTestHost.OtherPortalId,
            string.Join('|', line.Fields.Values),
            StringComparison.Ordinal);
    }
}
