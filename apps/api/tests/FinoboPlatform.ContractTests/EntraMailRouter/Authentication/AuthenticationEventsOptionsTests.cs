using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.EntraMailRouter.Authentication;
using Microsoft.Extensions.Options;
using Xunit;

namespace FinoboPlatform.ContractTests.EntraMailRouter.Authentication;

/// <summary>A revision whose tenant or registration is not configured refuses to start.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class AuthenticationEventsOptionsTests
{
    [Theory]
    [InlineData(nameof(AuthenticationEventsOptions.Instance))]
    [InlineData(nameof(AuthenticationEventsOptions.TenantId))]
    [InlineData(nameof(AuthenticationEventsOptions.ClientId))]
    [InlineData(nameof(AuthenticationEventsOptions.AppIdUri))]
    public async Task Refuses_to_start_with_a_blank_setting(string name)
    {
        var settings = SyntheticAuthenticationEvents.Settings();
        settings[SyntheticAuthenticationEvents.Key(name)] = string.Empty;

        var refusal = await Assert.ThrowsAsync<OptionsValidationException>(() => EntraMailRouterHost.StartAsync(settings));

        Assert.Contains(SyntheticAuthenticationEvents.Key(name), refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuses_to_start_with_a_plain_http_instance()
    {
        var settings = SyntheticAuthenticationEvents.Settings();
        settings[SyntheticAuthenticationEvents.Key(nameof(AuthenticationEventsOptions.Instance))] = "http://finobotest.ciamlogin.com/";

        await Assert.ThrowsAsync<OptionsValidationException>(() => EntraMailRouterHost.StartAsync(settings));
    }

    [Fact]
    public async Task Starts_with_every_setting_present()
    {
        await using var host = await EntraMailRouterHost.StartAsync(SyntheticAuthenticationEvents.Settings());

        Assert.NotNull(host.Client);
    }
}
