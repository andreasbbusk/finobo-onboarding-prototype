using FinoboPlatform.Api;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Auth.PlusAddresses;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace FinoboPlatform.ContractTests.Auth;

/// <summary>Which plus-address mode each environment gets, checked as a rule and as the application's wiring.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class PlusAddressWiringTests
{
    [Theory]
    [InlineData("Production", PlusAddressMode.RefuseAll)]
    [InlineData("Staging", PlusAddressMode.FinoboDomainOnly)]
    [InlineData("Development", PlusAddressMode.FinoboDomainOnly)]
    [InlineData(PlatformEnvironments.Test, PlusAddressMode.FinoboDomainOnly)]
    [InlineData("Preview", PlusAddressMode.FinoboDomainOnly)]
    public void Picks_the_mode_from_the_environment(string environmentName, PlusAddressMode expected) =>
        Assert.Equal(expected, PlatformPlusAddressPolicyStartup.ModeFor(EnvironmentNamed(environmentName)));

    // Through Program.cs, which the endpoint hosts only mirror module by module.
    [Theory]
    [InlineData("Production", false)]
    [InlineData("Staging", true)]
    [InlineData(PlatformEnvironments.Test, true)]
    public async Task The_application_accepts_a_plus_on_finobo_dk_only_outside_production(
        string environmentName,
        bool accepted)
    {
        await using var host = PlatformApiHost.Start(environmentName: environmentName);

        var policy = host.Services.GetRequiredService<PlusAddressPolicy>();

        Assert.Equal(accepted, policy.Allows("kunde+test@finobo.dk"));
        Assert.False(policy.Allows("kunde+test@gmail.com"));
    }

    private static IHostEnvironment EnvironmentNamed(string environmentName) =>
        WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = environmentName }).Environment;
}
