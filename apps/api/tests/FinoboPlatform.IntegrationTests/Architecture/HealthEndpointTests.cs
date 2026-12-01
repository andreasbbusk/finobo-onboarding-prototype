using System.Net;
using FinoboPlatform.Api;
using FinoboPlatform.Api.Configuration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Architecture;

/// <summary>Boots the real host in-process, so the solution is proved to run and not merely compile.</summary>
public sealed class HealthEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    // Pinned to Test: as Development the fixture reads the gitignored appsettings.Development.json
    // and would depend on a local database.
    public HealthEndpointTests(WebApplicationFactory<Program> factory) =>
        _factory = factory.WithWebHostBuilder(Configure);

    // Blanked so an exported KeyVault__Uri cannot fail this host.
    private static void Configure(IWebHostBuilder builder)
    {
        builder.UseEnvironment(PlatformEnvironments.Test);
        builder.UseSetting(PlatformConfigurationStartup.VaultAddressKey, string.Empty);
    }

    [Fact]
    public async Task Health_reports_ok()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            """{"status":"ok"}""",
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }
}
