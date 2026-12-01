using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Email.Interfaces;
using FinoboPlatform.Email;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FinoboPlatform.ContractTests.EntraMailRouter.OtpSend;

/// <summary>
/// The router sends through Resend or does not start, in every environment: the logging stand-in
/// would write the code into the log, so no configuration may reach it.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class OtpSendStartupTests
{
    private static readonly string[] EnvironmentNames = ["Development", "Test", "Staging", "Production"];

    private static readonly string[] RequiredSettings =
        [EmailTestHost.ApiKeySetting, .. Enum.GetValues<EmailKind>().Select(ResendOptions.SenderKey)];

    /// <summary>Each environment the API's email wiring distinguishes.</summary>
    public static TheoryData<string> Environments => [.. EnvironmentNames];

    /// <summary>Each environment with the Resend key, or one kind's address, left blank.</summary>
    public static TheoryData<string, string> MissingSettings =>
        [.. EnvironmentNames.SelectMany(environment =>
            RequiredSettings.Select(setting => (environment, setting)))];

    [Theory]
    [MemberData(nameof(Environments))]
    public async Task Registers_the_resend_client_in(string environmentName)
    {
        await using var host = await EntraMailRouterHost.StartAsync(environmentName: environmentName);
        using var scope = host.Services.CreateScope();

        Assert.IsType<ResendEmailClient>(scope.ServiceProvider.GetRequiredService<IEmailClient>());
    }

    [Theory]
    [MemberData(nameof(MissingSettings))]
    public async Task Refuses_to_start_without_a_resend_setting_in(string environmentName, string setting)
    {
        var settings = SyntheticAuthenticationEvents.Settings();
        settings[setting] = string.Empty;

        var refusal = await Assert.ThrowsAsync<OptionsValidationException>(
            () => EntraMailRouterHost.StartAsync(settings, environmentName: environmentName));

        Assert.Contains(setting, refusal.Message, StringComparison.Ordinal);
    }
}
