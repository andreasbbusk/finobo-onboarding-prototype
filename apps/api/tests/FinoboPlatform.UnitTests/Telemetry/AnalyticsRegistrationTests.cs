using System.Reflection;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.Telemetry.PostHog;
using Microsoft.Extensions.DependencyInjection;
using PostHog;
using Xunit;

namespace FinoboPlatform.UnitTests.Telemetry;

/// <summary>
/// The soft-disable: without a project token nothing is emitted, which is what
/// keeps local development and this suite out of the real PostHog project.
/// </summary>
public sealed class AnalyticsRegistrationTests
{
    [Fact]
    public void Registers_the_disabled_client_when_no_project_token_is_configured()
    {
        using var provider = Build(new AnalyticsOptions());

        Assert.Equal(
            "NullAnalyticsClient",
            provider.GetRequiredService<IAnalyticsClient>().GetType().Name);
    }

    [Fact]
    public void Registers_the_posthog_adapter_when_a_project_token_is_configured()
    {
        using var provider = Build(new AnalyticsOptions { ProjectToken = "phc_test" });

        Assert.Equal(
            "PostHogAnalyticsClient",
            provider.GetRequiredService<IAnalyticsClient>().GetType().Name);
    }

    [Fact]
    public void The_disabled_client_swallows_a_capture()
    {
        using var provider = Build(new AnalyticsOptions());

        provider.GetRequiredService<IAnalyticsClient>()
            .Capture("user-1", AnalyticsEvent.AuthLoggedIn);
    }

    [Fact]
    public void The_posthog_adapter_swallows_a_failing_capture()
    {
        var client = new ServiceCollection()
            .AddLogging()
            .AddSingleton(new AnalyticsOptions { Environment = "test" })
            .AddSingleton(UnreachablePostHogClient.Create())
            .AddSingleton<IAnalyticsClient>(services => ActivateAdapter(services))
            .BuildServiceProvider()
            .GetRequiredService<IAnalyticsClient>();

        client.Capture("user-1", AnalyticsEvent.AuthLoggedIn);
    }

    private static ServiceProvider Build(AnalyticsOptions options) =>
        new ServiceCollection()
            .AddLogging()
            .AddPlatformAnalytics(options)
            .BuildServiceProvider();

    /// <summary>
    /// Resolves the adapter the way the DI container does, since it is internal to
    /// Infrastructure and cannot be named here.
    /// </summary>
    private static IAnalyticsClient ActivateAdapter(IServiceProvider services)
    {
        var adapter = typeof(AnalyticsOptions).Assembly
            .GetType("FinoboPlatform.Infrastructure.Telemetry.PostHog.PostHogAnalyticsClient", throwOnError: true)!;

        return (IAnalyticsClient)ActivatorUtilities.CreateInstance(services, adapter);
    }

    /// <summary>
    /// A PostHog client that fails every call, as a dispatch proxy because the interface has eighteen
    /// members this test has no use for.
    /// </summary>
#pragma warning disable CA1852 // DispatchProxy generates a subtype at run time.
    private class UnreachablePostHogClient : DispatchProxy
    {
        /// <summary>A proxy standing in for the client.</summary>
        internal static IPostHogClient Create() => Create<IPostHogClient, UnreachablePostHogClient>();

        /// <summary>Every member fails.</summary>
        /// <exception cref="InvalidOperationException">Always.</exception>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new InvalidOperationException("PostHog is unreachable.");
    }
#pragma warning restore CA1852
}
