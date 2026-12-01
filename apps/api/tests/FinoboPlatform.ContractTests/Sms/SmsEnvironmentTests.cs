using FinoboPlatform.Api.Modules.Otp;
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

/// <summary>The SMS client and the fixed OTP code the host registers.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class SmsEnvironmentTests
{
    // Through the host's own registration: the prototype sends no SMS in any environment.
    [Theory]
    [InlineData("Development")]
    [InlineData("Prototype")]
    [InlineData("Production")]
    public void Every_environment_registers_the_logging_client(string environmentName)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = environmentName });

        builder.AddPlatformSms();

        using var provider = builder.Services.BuildServiceProvider();

        Assert.IsType<LoggingSmsClient>(provider.GetRequiredService<ISmsClient>());
    }

    // Through Program.cs, the one place that registers the client.
    [Fact]
    public async Task The_application_registers_one_sms_client()
    {
        await using var host = PlatformApiHost.Start();

        Assert.Single(host.Services.GetServices<ISmsClient>());
    }

    // A code the verify request would refuse could never be typed, so the host refuses to start with one.
    [Theory]
    [InlineData("123")]
    [InlineData("12345")]
    [InlineData("12a4")]
    public void A_fixed_code_that_is_not_four_digits_stops_the_start(string fixedCode)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { [OtpModuleStartup.FixedCodeKey] = fixedCode });

        var refusal = Assert.Throws<InvalidOperationException>(builder.AddOtpModule);

        Assert.Contains(OtpModuleStartup.FixedCodeKey, refusal.Message, StringComparison.Ordinal);
    }
}
