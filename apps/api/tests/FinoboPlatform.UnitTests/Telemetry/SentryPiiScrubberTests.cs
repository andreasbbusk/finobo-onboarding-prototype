using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using FinoboPlatform.UnitTests.Support;
using Sentry.Protocol;
using Xunit;

namespace FinoboPlatform.UnitTests.Telemetry;

/// <summary>
/// The scrubber over a whole error event, whose own fields keep personal data and whose breadcrumbs do not.
/// Each case asserts what survives as well as what goes, since an event stripped of its structure contains no
/// secret either.
/// </summary>
public sealed class SentryPiiScrubberTests
{
    private const string Filtered = PiiRedaction.Filtered;

    private readonly SentryEvent _original = SentryEventFixture.Build();

    private readonly SentryEvent _scrubbed;

    /// <summary>Scrubs the fixture event once, for every assertion in the class.</summary>
    /// <exception cref="InvalidOperationException">The fixture was dropped rather than redacted.</exception>
    public SentryPiiScrubberTests()
    {
        PiiRedaction.EnsureRulesLoaded();
        _scrubbed = SentryPiiScrubber.ScrubEvent(_original)
            ?? throw new InvalidOperationException("The fixture event was dropped instead of redacted.");
    }

    [Fact]
    public void Filters_deny_listed_request_headers_but_keeps_safe_ones()
    {
        Assert.Equal(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["authorization"] = Filtered,
                ["user-agent"] = "xunit",
                ["cookie"] = Filtered,
            },
            _scrubbed.Request!.Headers);
    }

    [Fact]
    public void Keeps_personal_query_values_and_filters_a_secret_one() =>
        Assert.Equal(
            $"email={SentryEventFixture.Email}&token={Filtered}&next=/dashboard",
            _scrubbed.Request!.QueryString);

    [Fact]
    public void Keeps_the_user()
    {
        Assert.Equal(SentryEventFixture.Email, _scrubbed.User.Email);
        Assert.Equal("user-1", _scrubbed.User.Id);
    }

    [Fact]
    public void Keeps_personal_extras()
    {
        Assert.Equal("+4512345678", _scrubbed.Extra["phone"]?.ToString());
        Assert.Equal("offer-9", _scrubbed.Extra["offerId"]?.ToString());
    }

    [Fact]
    public void Scrubs_breadcrumb_messages_and_data_with_every_rule()
    {
        var breadcrumb = Assert.Single(_scrubbed.Breadcrumbs);

        Assert.Equal($"The tenant rejected {Filtered}", breadcrumb.Message);
        Assert.Equal(Filtered, breadcrumb.Data!["token"]);
        Assert.Equal("400", breadcrumb.Data["status_code"]);
        Assert.Equal("http", breadcrumb.Category);
    }

    [Fact]
    public void Keeps_an_email_in_the_exception_message()
    {
        var exception = Assert.Single(_scrubbed.SentryExceptions!);

        Assert.Equal($"signInWithPassword failed for {SentryEventFixture.Email}", exception.Value);
        Assert.Equal("Error", exception.Type);
    }

    [Fact]
    public void Filters_secret_frame_vars_keeping_personal_vars_and_frame_metadata()
    {
        var frame = Assert.Single(Assert.Single(_scrubbed.SentryExceptions!).Stacktrace!.Frames);

        Assert.Equal(SentryEventFixture.Email, frame.Vars["email"]);
        Assert.Equal(Filtered, frame.Vars["password"]);
        Assert.Equal(Filtered, frame.Vars["code"]);
        Assert.Equal("offer-9", frame.Vars["offerId"]);
        Assert.Equal("auth.service.ts", frame.FileName);
        Assert.Equal(71, frame.LineNumber);
    }

    [Fact]
    public void Leaves_sdk_critical_envelope_fields_untouched()
    {
        Assert.Equal(_original.EventId, _scrubbed.EventId);
        Assert.Equal(_original.Timestamp, _scrubbed.Timestamp);
        Assert.Equal("POST /api/auth/login", _scrubbed.TransactionName);
        Assert.Equal(SentryLevel.Error, _scrubbed.Level);
        Assert.Equal("Linux", _scrubbed.Contexts.OperatingSystem.Name);
        Assert.Equal("node", _scrubbed.Contexts.Runtime.Name);
    }

    [Fact]
    public void Redacts_secrets_in_the_request_body_including_values_nested_in_arrays()
    {
        var body = RequestBody(_scrubbed);

        Assert.Equal(SentryEventFixture.Email, body["email"]!.GetValue<string>());
        Assert.Equal(Filtered, body["password"]!.GetValue<string>());
        Assert.Equal(1_000_000, body["loans"]![0]!["remainingDebt"]!.GetValue<int>());
        Assert.Equal("offer-9", body["loans"]![0]!["offerId"]!.GetValue<string>());
    }

    [Fact]
    public void Ships_no_secret_anywhere_in_the_serialized_payload()
    {
        var payload = SentryEventFixture.Serialize(_scrubbed);

        Assert.Contains(Filtered, payload, StringComparison.Ordinal);
        foreach (var secret in SentryEventFixture.SecretValues)
        {
            Assert.DoesNotContain(secret, payload, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Keeps_postgres_row_values_on_the_event_but_filters_a_cpr_in_them()
    {
        const string row = "Failing row contains (0101901234, Testvej 42, 3600.00).";
        var sentryEvent = new SentryEvent
        {
            SentryExceptions =
            [
                new SentryException
                {
                    Type = "Npgsql.PostgresException",
                    Value = $"42501: permission denied for table person\n\nDETAIL: {row}",
                },
            ],
        };
        sentryEvent.SetExtra("Detail", row);

        var scrubbed = SentryPiiScrubber.ScrubEvent(sentryEvent)
            ?? throw new InvalidOperationException("The postgres-detail event was dropped instead of redacted.");
        var expected = $"Failing row contains ({Filtered}, Testvej 42, 3600.00).";

        Assert.Equal(
            $"42501: permission denied for table person\n\nDETAIL: {expected}",
            Assert.Single(scrubbed.SentryExceptions!).Value);
        Assert.Equal(expected, scrubbed.Extra["Detail"]?.ToString());
    }

    [Theory]
    [InlineData("""Failing row contains ("secret)", 3600.00).""", "secret)")]
    [InlineData("Failing row contains (secret), 3600.00).", "secret)")]
    [InlineData("Failing row contains (O'Brien, 3600.00).", "O'Brien")]
    [InlineData("Failing row contains (line1\nsecret-address, 3600.00).", "secret-address")]
    public void Filters_a_failing_row_in_a_breadcrumb_that_a_tuple_parser_cannot_close(string detail, string leaked)
    {
        var sentryEvent = new SentryEvent { Message = "a query failed" };
        sentryEvent.AddBreadcrumb($"42501: permission denied for table person\n\nDETAIL: {detail}");

        var scrubbed = SentryPiiScrubber.ScrubEvent(sentryEvent)
            ?? throw new InvalidOperationException("The unescaped-detail event was dropped instead of redacted.");
        var breadcrumb = Assert.Single(scrubbed.Breadcrumbs).Message;

        Assert.NotNull(breadcrumb);
        Assert.Contains("42501", breadcrumb, StringComparison.Ordinal);
        Assert.Contains(Filtered, breadcrumb, StringComparison.Ordinal);
        Assert.DoesNotContain(leaked, breadcrumb, StringComparison.Ordinal);
        Assert.DoesNotContain("3600.00", breadcrumb, StringComparison.Ordinal);
    }

    [Fact]
    public void Drops_the_payload_when_redaction_itself_fails()
    {
        var dropped = SentryPiiScrubber.Scrub<SentryEvent>(
            SentryEventFixture.Build(),
            _ => throw new InvalidOperationException("boom"),
            PiiRedaction.ScrubErrorEvent,
            SentryEvent.FromJson);

        Assert.Null(dropped);
    }

    [Fact]
    public void Keeps_the_payload_when_redaction_succeeds()
    {
        var kept = SentryPiiScrubber.Scrub<SentryEvent>(
            SentryEventFixture.Build(),
            SentryEventFixture.SerializeToNode,
            PiiRedaction.ScrubErrorEvent,
            SentryEvent.FromJson);

        Assert.NotNull(kept);
    }

    [Fact]
    public void Truncates_deep_nesting_instead_of_dropping_the_event()
    {
        var deep = new SentryEvent();
        deep.SetExtra("deep", SentryEventFixture.NestedToDepth(64));

        var scrubbed = SentryPiiScrubber.ScrubEvent(deep);

        Assert.NotNull(scrubbed);
        var payload = SentryEventFixture.Serialize(scrubbed);
        Assert.Contains(Filtered, payload, StringComparison.Ordinal);
        Assert.DoesNotContain("offer-9", payload, StringComparison.Ordinal);
    }

    private static System.Text.Json.Nodes.JsonNode RequestBody(SentryEvent scrubbed) =>
        System.Text.Json.Nodes.JsonNode.Parse(
            System.Text.Json.JsonSerializer.Serialize(scrubbed.Request!.Data))!;
}
