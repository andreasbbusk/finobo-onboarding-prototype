using System.Diagnostics;
using System.Net;
using FinoboPlatform.Infrastructure.HubSpot;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpot;

/// <summary>
/// The HubSpot transport: what it sends and what each failure becomes, through the real registration,
/// portal guard, retry pipeline and HttpClient deadline with a handler at the socket.
/// </summary>
public sealed class HubSpotTransportTests
{
    private const string ContactPath = "crm/objects/2026-03/contacts/search";

    /// <summary>Bounds a call that should have hit its deadline, so a hang fails instead of stalling the suite.</summary>
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(5);

    private static readonly HubSpotRequest Read = new("probe.read", HttpMethod.Get, "probe/read");

    private static readonly HubSpotRequest Search = new("contacts.search", HttpMethod.Post, ContactPath)
    {
        Body = new { limit = 1 },
        IsReadOnly = true,
    };

    private static readonly HubSpotRequest Write = new("contacts.create", HttpMethod.Post, "crm/objects/2026-03/contacts")
    {
        Body = new { properties = new Dictionary<string, string>(StringComparer.Ordinal) { ["firstname"] = "Test" } },
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_call_goes_to_the_api_root_bearing_the_access_token()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.OK, "{}"));

        await host.Transport.SendAsync<Probe>(Read, Cancellation);
        var call = Assert.Single(host.Calls);

        Assert.Equal("https://api.hubapi.com/probe/read", call.Uri.AbsoluteUri);
        Assert.Equal(HttpMethod.Get, call.Method);
        Assert.Equal($"Bearer {HubSpotTestHost.AccessToken}", call.Authorization);
    }

    [Fact]
    public async Task A_body_goes_out_as_json_with_its_dictionary_keys_untouched()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.Created, "{}"));

        await host.Transport.SendAsync<Probe>(Write, Cancellation);

        Assert.Equal("""{"properties":{"firstname":"Test"}}""", Assert.Single(host.Calls).Body);
    }

    [Fact]
    public async Task A_2xx_body_binds_to_the_response_type()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.OK, """{"total":3}"""));

        var page = await host.Transport.SendAsync<Probe>(Search, Cancellation);

        Assert.Equal(3, page.Total);
    }

    [Fact]
    public async Task A_call_that_reads_no_body_succeeds_on_a_204()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.NoContent, string.Empty));

        await host.Transport.SendAsync(Write, Cancellation);

        Assert.Single(host.Calls);
    }

    [Fact]
    public async Task A_refusal_carries_its_status_and_category_and_none_of_its_body()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.BadRequest, """
            {"status":"error","message":"Property values were not valid: anna@example.dk",
             "category":"VALIDATION_ERROR","correlationId":"4a5b6c7d-0000-0000-0000-000000000000"}
            """));

        var refused = await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync<Probe>(Write, Cancellation));

        Assert.Equal(HubSpotFailureKind.Http, refused.Kind);
        Assert.Equal(400, refused.Status);
        Assert.Equal("VALIDATION_ERROR", refused.Category);
        Assert.Contains("contacts.create", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("anna@example.dk", refused.Message, StringComparison.Ordinal);
        Assert.Null(refused.InnerException);
    }

    // A category that is not HubSpot's constant shape could be echoed input, so it is dropped.
    [Theory]
    [InlineData("<html>gateway</html>")]
    [InlineData("")]
    [InlineData("""{"status":"error"}""")]
    [InlineData("""{"category":"anna@example.dk"}""")]
    [InlineData("""{"category":42}""")]
    [InlineData("""["VALIDATION_ERROR"]""")]
    public async Task A_refusal_without_a_category_of_hubspots_shape_carries_none(string body)
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.BadGateway, body));

        var refused = await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync(Write, Cancellation));

        Assert.Equal(502, refused.Status);
        Assert.Null(refused.Category);
    }

    [Theory]
    [InlineData("<html>gateway</html>")]
    [InlineData("null")]
    [InlineData("""{"total":"three"}""")]
    public async Task A_2xx_body_that_does_not_bind_is_an_invalid_body(string body)
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.OK, body));

        var refused = await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync<Probe>(Read, Cancellation));

        Assert.Equal(HubSpotFailureKind.InvalidBody, refused.Kind);
        Assert.Equal(200, refused.Status);
    }

    [Theory]
    [InlineData("https://attacker.example/steal")]
    [InlineData("//attacker.example/steal")]
    public async Task A_path_that_would_carry_the_token_off_hubspot_never_reaches_a_socket(string path)
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.OK, "{}"));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Transport.SendAsync<Probe>(new HubSpotRequest("probe.escape", HttpMethod.Get, path), Cancellation));

        Assert.Empty(host.Handler.Requests);
    }

    [Fact]
    public async Task A_transient_failure_on_a_get_is_retried_once()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.ServiceUnavailable, "down"));

        var refused = await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync<Probe>(Read, Cancellation));

        Assert.Equal(503, refused.Status);
        Assert.Equal(2, host.Calls.Count);
    }

    [Fact]
    public async Task A_transient_failure_on_a_read_only_post_is_retried_once()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.ServiceUnavailable, "down"));

        await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync<Probe>(Search, Cancellation));

        Assert.Equal(2, host.Calls.Count);
        Assert.All(host.Calls, call => Assert.Equal("""{"limit":1}""", call.Body));
    }

    [Fact]
    public async Task A_post_that_writes_is_never_retried()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.ServiceUnavailable, "down"));

        await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync<Probe>(Write, Cancellation));

        Assert.Single(host.Calls);
    }

    [Theory]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task A_write_marked_read_only_is_still_never_retried(string method)
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.ServiceUnavailable, "down"));
        var write = new HubSpotRequest("contacts.write", new HttpMethod(method), "crm/objects/2026-03/contacts/1")
        {
            IsReadOnly = true,
        };

        await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync(write, Cancellation));

        Assert.Single(host.Calls);
    }

    // Past the 64 KB read for a category, and within the download cap.
    [Fact]
    public async Task An_oversized_refusal_is_still_a_hubspot_exception_without_a_category()
    {
        var oversized = $$"""{"category":"BAD_GATEWAY","message":"{{new string('x', 256 * 1024)}}"}""";
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.BadGateway, oversized));

        var refused = await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync(Write, Cancellation));

        Assert.Equal(HubSpotFailureKind.Http, refused.Kind);
        Assert.Equal(502, refused.Status);
        Assert.Null(refused.Category);
    }

    [Fact]
    public async Task A_refusal_with_a_charset_nobody_knows_is_still_read_as_hubspots_json()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.ConfirmingThen((_, _) => Task.FromResult(
            BogusCharset(HttpStatusCode.BadGateway, """{"category":"BAD_GATEWAY"}"""))));

        var refused = await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync<Probe>(Write, Cancellation));

        Assert.Equal(502, refused.Status);
        Assert.Equal("BAD_GATEWAY", refused.Category);
    }

    [Fact]
    public async Task An_answer_with_a_charset_nobody_knows_is_still_read_as_utf8_json()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.ConfirmingThen((_, _) => Task.FromResult(
            BogusCharset(HttpStatusCode.OK, """{"total":2}"""))));

        var page = await host.Transport.SendAsync<Probe>(Read, Cancellation);

        Assert.Equal(2, page.Total);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task A_body_over_the_download_cap_is_a_hubspot_exception(HttpStatusCode status)
    {
        var oversized = $$"""{"total":1,"padding":"{{new string('x', 2 * 1024 * 1024)}}"}""";
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(status, oversized));

        var refused = await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync<Probe>(Write, Cancellation));

        Assert.Equal(HubSpotFailureKind.InvalidBody, refused.Kind);
        Assert.Single(host.Calls);
    }

    [Fact]
    public async Task A_body_under_the_download_cap_still_binds()
    {
        var large = $$"""{"total":4,"padding":"{{new string('x', 512 * 1024)}}"}""";
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.OK, large));

        var page = await host.Transport.SendAsync<Probe>(Read, Cancellation);

        Assert.Equal(4, page.Total);
    }

    [Fact]
    public async Task A_rate_limit_is_answered_rather_than_retried()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.TooManyRequests, """
            {"status":"error","message":"You have reached your ten_secondly_rolling limit.",
             "errorType":"RATE_LIMIT","policyName":"TEN_SECONDLY_ROLLING","category":"RATE_LIMITS"}
            """));

        var refused = await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync<Probe>(Read, Cancellation));

        Assert.Equal(429, refused.Status);
        Assert.Equal("RATE_LIMITS", refused.Category);
        Assert.Single(host.Calls);
    }

    [Fact]
    public async Task A_hubspot_that_never_answers_is_a_timeout()
    {
        using var host = HubSpotTestHost.With(
            HubSpotTestHost.ConfirmingThen(NeverAnswering),
            options =>
            {
                options.AttemptTimeout = TimeSpan.FromMilliseconds(50);
                options.TotalTimeout = TimeSpan.FromMilliseconds(300);
            });

        var refused = await Assert.ThrowsAsync<HubSpotException>(() =>
            host.Transport.SendAsync<Probe>(Read, Cancellation).WaitAsync(Guard, Cancellation));

        Assert.Equal(HubSpotFailureKind.Timeout, refused.Kind);
        Assert.Null(refused.Status);
    }

    // A pipeline timeout ends at the headers; HttpClient buffers the body after that.
    [Fact]
    public async Task A_hubspot_that_stalls_the_body_is_a_timeout_without_a_retry()
    {
        using var host = HubSpotTestHost.With(
            HubSpotTestHost.ConfirmingThen((_, _) => Task.FromResult(RecordingHttpHandler.StalledBody())),
            options =>
            {
                options.AttemptTimeout = TimeSpan.FromMilliseconds(50);
                options.TotalTimeout = TimeSpan.FromMilliseconds(300);
            });

        var refused = await Assert.ThrowsAsync<HubSpotException>(() =>
            host.Transport.SendAsync<Probe>(Read, Cancellation).WaitAsync(Guard, Cancellation));

        Assert.Equal(HubSpotFailureKind.Timeout, refused.Kind);
        Assert.Single(host.Calls);
    }

    [Fact]
    public async Task A_read_slower_than_one_attempt_is_cut_at_the_attempt_timeout()
    {
        using var host = SlowHost();

        var refused = await Assert.ThrowsAsync<HubSpotException>(() =>
            host.Transport.SendAsync<Probe>(Read, Cancellation).WaitAsync(Guard, Cancellation));

        Assert.Equal(HubSpotFailureKind.Timeout, refused.Kind);
    }

    // The same answer time as the read above: a write is never retried, so it keeps the whole deadline.
    [Fact]
    public async Task A_write_slower_than_one_attempt_is_given_the_whole_deadline()
    {
        using var host = SlowHost();

        var created = await host.Transport.SendAsync<Probe>(Write, Cancellation).WaitAsync(Guard, Cancellation);

        Assert.Equal(1, created.Total);
    }

    [Fact]
    public async Task A_caller_that_cancels_is_not_reported_as_an_outage()
    {
        using var host = HubSpotTestHost.With(
            HubSpotTestHost.ConfirmingThen(NeverAnswering),
            options => options.TotalTimeout = TimeSpan.FromMinutes(1));
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        caller.CancelAfter(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            host.Transport.SendAsync<Probe>(Write, caller.Token).WaitAsync(Guard, Cancellation));
    }

    /// <summary>A host whose calls answer after 300 ms, beyond a 100 ms attempt and within a 2 s deadline.</summary>
    private static HubSpotTestHost SlowHost() =>
        HubSpotTestHost.With(
            HubSpotTestHost.ConfirmingThen(async (_, token) =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(300), token);

                return RecordingHttpHandler.Response(HttpStatusCode.OK, """{"total":1}""");
            }),
            options =>
            {
                options.AttemptTimeout = TimeSpan.FromMilliseconds(100);
                options.TotalTimeout = TimeSpan.FromSeconds(2);
            });

    /// <summary>A JSON body whose content type names a charset .NET cannot decode.</summary>
    private static HttpResponseMessage BogusCharset(HttpStatusCode status, string body)
    {
        var response = RecordingHttpHandler.Response(status, body);
        response.Content.Headers.ContentType!.CharSet = "bogus-charset";

        return response;
    }

    private static async Task<HttpResponseMessage> NeverAnswering(RecordedRequest request, CancellationToken token)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, token);

        throw new UnreachableException();
    }

    /// <summary>A response shape for the probe calls.</summary>
    private sealed record Probe(int Total);
}
