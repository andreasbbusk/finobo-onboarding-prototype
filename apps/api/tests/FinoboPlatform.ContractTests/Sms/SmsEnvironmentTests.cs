using FinoboPlatform.Api.Sms;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Sms.Interfaces;
using FinoboPlatform.Infrastructure.Sms;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.ContractTests.Sms;

/// <summary>Which SMS client the host registers in each environment.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class SmsEnvironmentTests
{
    private static readonly Dictionary<string, string?> NoCredentials = new()
    {
        [$"{InMobileOptions.SectionName}:{nameof(InMobileOptions.ApiKey)}"] = string.Empty,
        [$"{InMobileOptions.SectionName}:{nameof(InMobileOptions.Sender)}"] = string.Empty,
    };

    // Through the host's own registration, which PlatformEnvironmentsTests cannot see.
    [Theory]
    [InlineData("Development", typeof(LoggingSmsClient))]
    [InlineData("Production", typeof(UnconfiguredSmsClient))]
    [InlineData("Staging", typeof(UnconfiguredSmsClient))]
    public void A_host_with_no_inmobile_credentials_registers(string environmentName, Type client)
    {
        var builder = WebApplication.CreateSlimBuilder(
            new WebApplicationOptions { EnvironmentName = environmentName });

        builder.Configuration.AddInMemoryCollection(NoCredentials);
        builder.AddPlatformSms();

        using var provider = builder.Services.BuildServiceProvider();

        Assert.IsType(client, provider.GetRequiredService<ISmsClient>());
    }

    // Through Program.cs, the one place that registers the client.
    [Fact]
    public async Task The_application_registers_one_sms_client()
    {
        await using var host = PlatformApiHost.Start();

        Assert.Single(host.Services.GetServices<ISmsClient>());
    }
}
