using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Email.Interfaces;
using FinoboPlatform.Email;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.ContractTests.PlatformEmail;

/// <summary>That a configured Resend client resolves from a request scope, as the SDK's client is scoped.</summary>
// The folder is not Email/: that namespace would hide FinoboPlatform.Core.Contracts.Email from sibling tests.
public sealed class PlatformEmailRegistrationTests
{
    [Fact]
    public void A_configured_resend_client_resolves_from_a_request_scope()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddPlatformEmail(EmailTestHost.Configured());

        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope();

        Assert.IsType<ResendEmailClient>(scope.ServiceProvider.GetRequiredService<IEmailClient>());
    }
}
