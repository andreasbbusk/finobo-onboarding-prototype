using FinoboPlatform.Api.Modules.Auth;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Email.Interfaces;
using FinoboPlatform.Email;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FinoboPlatform.ContractTests.PlatformEmail;

/// <summary>Which email client the auth module registers in each environment.</summary>
public sealed class EmailEnvironmentTests
{
    // CreateSlimBuilder still loads appsettings.{Environment}.json, so an empty collection
    // would keep a developer's Resend key and this case would no longer be "no key".
    private static readonly Dictionary<string, string?> NoResendKey = new()
    {
        [EmailTestHost.ApiKeySetting] = string.Empty,
    };

    // Through the module's own registration: a Production host on the logging stand-in would
    // write the six-digit code into a log line, and PlatformEnvironmentsTests cannot see the wiring.
    [Theory]
    [InlineData("Development", typeof(LoggingEmailClient))]
    [InlineData("Production", typeof(UnconfiguredEmailClient))]
    [InlineData("Staging", typeof(UnconfiguredEmailClient))]
    public void A_host_with_no_resend_key_registers(string environmentName, Type client) =>
        Assert.IsType(client, RegisteredClient(environmentName, NoResendKey));

    // A key is a deliberate attempt to send, so a missing address fails even where a stand-in is allowed.
    [Theory]
    [InlineData("Development")]
    [InlineData("Staging")]
    [InlineData("Production")]
    public void A_host_with_a_resend_key_and_no_account_address_refuses_to_start(string environmentName)
    {
        var settings = new Dictionary<string, string?> { [EmailTestHost.ApiKeySetting] = EmailTestHost.ApiKey };

        var refusal = Assert.Throws<OptionsValidationException>(() => RegisteredClient(environmentName, settings));

        Assert.Contains(ResendOptions.SenderKey(EmailKind.Account), refusal.Message, StringComparison.Ordinal);
    }

    private static IEmailClient RegisteredClient(
        string environmentName,
        IReadOnlyDictionary<string, string?>? settings = null)
    {
        var builder = WebApplication.CreateSlimBuilder(
            new WebApplicationOptions { EnvironmentName = environmentName });

        builder.Configuration.AddInMemoryCollection(settings ?? new Dictionary<string, string?>());
        builder.AddAuthModule();

        using var provider = builder.Services.BuildServiceProvider();

        return provider.GetRequiredService<IEmailClient>();
    }
}
