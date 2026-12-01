using FinoboPlatform.Infrastructure.Telemetry.PostHog;
using Xunit;

namespace FinoboPlatform.UnitTests.Telemetry;

/// <summary>
/// The two properties the API stamps on every captured event — <c>source</c> and
/// <c>environment</c> — and the fact that a caller cannot relabel either.
/// </summary>
public sealed class AnalyticsPropertiesTests
{
    [Fact]
    public void Stamps_the_source_and_environment_on_an_event_with_no_properties()
    {
        var captured = AnalyticsProperties.WithOrigin(properties: null, environment: "production");

        Assert.Equal("api", captured["source"]);
        Assert.Equal("production", captured["environment"]);
    }

    [Fact]
    public void Keeps_the_callers_properties_alongside_them()
    {
        var captured = AnalyticsProperties.WithOrigin(
            new Dictionary<string, object>(StringComparer.Ordinal) { ["plan"] = "basic" },
            environment: "development");

        Assert.Equal("basic", captured["plan"]);
        Assert.Equal("api", captured["source"]);
        Assert.Equal("development", captured["environment"]);
    }

    [Fact]
    public void Refuses_to_let_a_caller_relabel_where_the_event_came_from()
    {
        var captured = AnalyticsProperties.WithOrigin(
            new Dictionary<string, object>(StringComparer.Ordinal) { ["source"] = "web" },
            environment: "production");

        Assert.Equal("api", captured["source"]);
    }
}
