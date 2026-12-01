using System.Diagnostics;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Xunit;

namespace FinoboPlatform.UnitTests.Telemetry;

/// <summary>What the trace exporter's scrub does to a span before it leaves.</summary>
public sealed class SentrySpanScrubberTests
{
    private const string Email = "john.roe@example.dk";

    public SentrySpanScrubberTests() => PiiRedaction.EnsureRulesLoaded();

    [Fact]
    public void Refuses_a_span_whose_attribute_key_repeats()
    {
        using var span = new Activity("probe").AddTag("probe.text", "first").AddTag("probe.text", Email);

        Assert.Throws<InvalidOperationException>(() => SentrySpanScrubber.Scrub(span));
    }

    [Fact]
    public void Scrubs_the_same_attribute_when_its_key_appears_once()
    {
        using var span = new Activity("probe").AddTag("probe.text", Email);

        SentrySpanScrubber.Scrub(span);

        Assert.Equal(PiiRedaction.Filtered, span.GetTagItem("probe.text"));
    }

    [Fact]
    public void Scrubs_the_span_name()
    {
        using var span = new Activity("probe") { DisplayName = $"GET /contacts/{Email}" };

        SentrySpanScrubber.Scrub(span);

        Assert.Equal("GET /contacts/[Filtered]", span.DisplayName);
    }

    [Fact]
    public void Scrubs_the_status_description_and_keeps_the_status()
    {
        using var span = new Activity("probe").SetStatus(ActivityStatusCode.Error, $"no contact {Email}");

        SentrySpanScrubber.Scrub(span);

        Assert.Equal((ActivityStatusCode.Error, "no contact [Filtered]"), (span.Status, span.StatusDescription));
    }

    [Fact]
    public void Filters_every_query_value_and_scrubs_the_keys()
    {
        // Without a leading '?' only the query scrub filters the first value, so this fails if the scrubber stops calling it.
        using var span = new Activity("probe").AddTag("url.query", $"street=Vestergade%2012&{Email}&page=2");

        SentrySpanScrubber.Scrub(span);

        Assert.Equal("street=[Filtered]&[Filtered]&page=[Filtered]", span.GetTagItem("url.query"));
    }

    [Fact]
    public void Clears_the_trace_state()
    {
        using var span = new Activity("probe") { TraceStateString = $"vendor={Email}" };

        SentrySpanScrubber.Scrub(span);

        Assert.Null(span.TraceStateString);
    }

    [Fact]
    public void Scrubs_each_element_of_an_array_attribute_and_keeps_a_numeric_one()
    {
        int[] codes = [200, 503];
        using var span = new Activity("probe").AddTag("probe.texts", new[] { Email, "kept" }).AddTag("probe.codes", codes);

        SentrySpanScrubber.Scrub(span);

        Assert.Equal(new[] { PiiRedaction.Filtered, "kept" }, span.GetTagItem("probe.texts"));
        Assert.Same(codes, span.GetTagItem("probe.codes"));
    }
}
