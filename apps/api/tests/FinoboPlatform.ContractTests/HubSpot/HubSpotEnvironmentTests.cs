using FinoboPlatform.Api.HubSpot;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Infrastructure.HubSpot;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.ContractTests.HubSpot;

/// <summary>What the host's HubSpot wiring does with no access token in each environment.</summary>
public sealed class HubSpotEnvironmentTests
{
    private static readonly HubSpotRequest Probe = new("probe.read", HttpMethod.Get, "probe/read");

    private static readonly string StandInCategory = typeof(LoggingHubSpotHandler).FullName!;

    // Through the host's own registration, which PlatformEnvironmentsTests cannot see.
    [Theory]
    [InlineData("Development", true)]
    [InlineData("Test", true)]
    [InlineData("Staging", false)]
    [InlineData("Production", false)]
    public async Task A_host_with_no_access_token_sends_nothing_and_logs_the_call_only_in(
        string environmentName,
        bool logs)
    {
        var capture = new CapturingLoggerProvider();
        var builder = WebApplication.CreateSlimBuilder(
            new WebApplicationOptions { EnvironmentName = environmentName });

        builder.Configuration.AddInMemoryCollection(
            [KeyValuePair.Create<string, string?>($"{HubSpotOptions.SectionName}:{nameof(HubSpotOptions.AccessToken)}", string.Empty)]);
        builder.Logging.ClearProviders().AddProvider(capture);
        builder.AddPlatformHubSpot();

        await using var provider = builder.Services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        var refused = await Assert.ThrowsAsync<HubSpotException>(() => provider
            .GetRequiredService<HubSpotTransport>()
            .SendAsync(Probe, TestContext.Current.CancellationToken));

        Assert.Equal(HubSpotFailureKind.NotConfigured, refused.Kind);
        Assert.Equal(logs, capture.Records.Any(record => record.Category == StandInCategory));
    }
}
