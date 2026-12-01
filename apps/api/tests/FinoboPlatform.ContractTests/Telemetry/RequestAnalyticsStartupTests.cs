using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.Telemetry;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace FinoboPlatform.ContractTests.Telemetry;

/// <summary>How the request's PostHog id headers become the <see cref="RequestAnalyticsService"/> services capture through.</summary>
public sealed class RequestAnalyticsStartupTests
{
    [Fact]
    public void A_header_sent_twice_is_dropped()
    {
        var (requestAnalytics, captured) = Resolve(new()
        {
            [PlatformHeaders.PosthogDistinctId] = new StringValues(["ph-1", "ph-2"]),
            [PlatformHeaders.PosthogSessionId] = new StringValues(["session-1", "session-2"]),
        });

        requestAnalytics.Capture(AnalyticsEvent.CalculatorMeetingBooked, new Dictionary<string, object>());

        Assert.Null(requestAnalytics.DistinctId);
        Assert.Null(requestAnalytics.SessionId);
        Assert.Empty(captured);
    }

    [Fact]
    public void A_session_id_without_a_distinct_id_is_read_but_captures_nothing()
    {
        var (requestAnalytics, captured) = Resolve(new() { [PlatformHeaders.PosthogSessionId] = "session-1" });

        requestAnalytics.Capture(AnalyticsEvent.CalculatorMeetingBooked, new Dictionary<string, object>());

        Assert.Equal("session-1", requestAnalytics.SessionId);
        Assert.Empty(captured);
    }

    [Fact]
    public void A_scope_outside_a_request_captures_nothing()
    {
        var (requestAnalytics, captured) = Resolve(headers: null);

        requestAnalytics.Capture(AnalyticsEvent.CalculatorMeetingBooked, new Dictionary<string, object>());

        Assert.Empty(captured);
    }

    private static (RequestAnalyticsService RequestAnalytics, IReadOnlyList<CapturedEvent> Captured) Resolve(Dictionary<string, StringValues>? headers)
    {
        var analytics = new RecordingAnalyticsClient();
        using var provider = new ServiceCollection()
            .AddSingleton<IAnalyticsClient>(analytics)
            .AddRequestAnalytics()
            .BuildServiceProvider();

        if (headers is not null)
        {
            var context = new DefaultHttpContext();
            foreach (var (name, value) in headers)
            {
                context.Request.Headers[name] = value;
            }

            provider.GetRequiredService<IHttpContextAccessor>().HttpContext = context;
        }

        using var scope = provider.CreateScope();
        return (scope.ServiceProvider.GetRequiredService<RequestAnalyticsService>(), analytics.Captured);
    }
}
