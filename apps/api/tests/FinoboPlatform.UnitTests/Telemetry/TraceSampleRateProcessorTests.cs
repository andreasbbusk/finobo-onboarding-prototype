using System.Diagnostics;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Xunit;

namespace FinoboPlatform.UnitTests.Telemetry;

public sealed class TraceSampleRateProcessorTests
{
    [Fact]
    public void Gives_every_span_of_a_trace_that_starts_here_the_hosts_rate()
    {
        using var processor = new TraceSampleRateProcessor(0.25);
        using var root = Start(processor, new Activity("root"));
        using var child = Start(processor, new Activity("child"));
        using var grandchild = Start(processor, new Activity("grandchild"));

        Assert.Equal([0.25, 0.25, 0.25], Rates(root, child, grandchild));
    }

    [Fact]
    public void Gives_the_spans_under_a_continued_trace_the_rate_its_server_span_carries()
    {
        using var processor = new TraceSampleRateProcessor(0.25);
        using var server = Start(processor, new Activity("server").SetParentId(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom()));
        Assert.Null(server.GetTagItem(TracingStartup.ClientSampleRateAttribute));

        // As the host's enrichment does once the server span has started.
        server.SetTag(TracingStartup.ClientSampleRateAttribute, 0.1);
        using var child = Start(processor, new Activity("child"));
        using var grandchild = Start(processor, new Activity("grandchild"));

        Assert.Equal([0.1, 0.1, 0.1], Rates(server, child, grandchild));
    }

    private static Activity Start(TraceSampleRateProcessor processor, Activity span)
    {
        processor.OnStart(span.Start());
        return span;
    }

    private static IEnumerable<object?> Rates(params Activity[] spans) =>
        spans.Select(span => span.GetTagItem(TracingStartup.ClientSampleRateAttribute));
}
