using FinoboPlatform.Api;
using FinoboPlatform.Api.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FinoboPlatform.ContractTests.Architecture;

/// <summary>
/// What a vault-backed revision has to hold before it serves. Each case starts a
/// real host because the claim is that <c>Host.StartAsync</c> fails.
/// </summary>
public sealed class VaultBackedConfigurationTests
{
    private const string ConnectionString = "ConnectionStrings:Platform";
    private const string ProxySecret = "TrustedProxy:Secret";
    private const string ProofSecret = "OnboardingProof:Secret";
    private const string MeetingsEmailKeySecret = "Meetings:EmailKeySecret";
    private const string TenantInstance = "Entra:Customers:Instance";
    private const string TenantId = "Entra:Customers:TenantId";
    private const string TenantClientId = "Entra:Customers:ClientId";
    private const string TenantDomain = "Entra:Customers:Domain";
    private const string TenantNativeClientId = "Entra:Customers:NativeClientId";
    private const string TenantCertificate = "Entra:Customers:GraphCertificate";

    [Fact]
    public async Task Starts_on_a_complete_configuration()
    {
        await using var host = Host(Complete());

        await host.StartAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(ConnectionString)]
    [InlineData(ProxySecret)]
    [InlineData(ProofSecret)]
    [InlineData(MeetingsEmailKeySecret)]
    [InlineData(TenantInstance)]
    [InlineData(TenantId)]
    [InlineData(TenantClientId)]
    [InlineData(TenantDomain)]
    [InlineData(TenantNativeClientId)]
    [InlineData(TenantCertificate)]
    public async Task Refuses_to_start_without_a_required_value(string key)
    {
        var settings = Complete();
        settings.Remove(key);

        Assert.Contains($"{key} is not configured.", await FailureAsync(settings), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ProofSecret)]
    [InlineData(MeetingsEmailKeySecret)]
    public async Task Refuses_to_start_on_an_hmac_secret_shorter_than_the_digest_it_signs(string key)
    {
        var settings = Complete();
        settings[key] = new string('s', 31);

        Assert.Contains(
            $"{key} is shorter than 32 characters.",
            await FailureAsync(settings),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Raadtilbolig:BaseAddress")]
    [InlineData("Raadtilbolig:CognitoTokenUrl")]
    [InlineData(TenantInstance)]
    [InlineData("HubSpot:BaseAddress")]
    public async Task Refuses_to_start_on_a_provider_address_that_is_not_https(string key)
    {
        var settings = Complete();
        settings[key] = "http://api.raadtilbolig.dk/";

        Assert.Contains($"{key} is not an https URL.", await FailureAsync(settings), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Starts_with_no_staff_section_at_all()
    {
        var settings = Complete();

        // No workforce registration exists yet, so an absent section is normal (D133).
        Assert.DoesNotContain(settings.Keys, key => key.StartsWith("Entra:Staff", StringComparison.Ordinal));

        await using var host = Host(settings);

        await host.StartAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Starts_without_the_credentials_that_only_disable_a_feature()
    {
        var settings = Complete();
        settings["InMobile:ApiKey"] = string.Empty;
        settings["Analytics:ProjectToken"] = string.Empty;
        settings["Raadtilbolig:CognitoClientSecret"] = string.Empty;
        settings["Sentry:Dsn"] = string.Empty;

        await using var host = Host(settings);

        await host.StartAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Names_every_problem_in_one_failure()
    {
        // Two rules, so one check reporting twice cannot satisfy the assertion.
        var settings = Complete();
        settings.Remove(ProxySecret);
        settings["Raadtilbolig:BaseAddress"] = "http://api.raadtilbolig.dk/";

        var failure = await FailureAsync(settings);

        Assert.Contains($"{ProxySecret} is not configured.", failure, StringComparison.Ordinal);
        Assert.Contains("Raadtilbolig:BaseAddress is not an https URL.", failure, StringComparison.Ordinal);
    }

    /// <summary>The message the refused start reports, naming every problem it found.</summary>
    private static async Task<string> FailureAsync(Dictionary<string, string?> settings)
    {
        await using var host = Host(settings);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.StartAsync(TestContext.Current.CancellationToken));

        return failure.Message;
    }

    private static Dictionary<string, string?> Complete() => new(StringComparer.OrdinalIgnoreCase)
    {
        [ConnectionString] = "Host=db;Database=postgres;Username=finobo_app;Password=secret",
        [ProxySecret] = "a-proxy-secret",
        [ProofSecret] = new string('p', 32),
        [MeetingsEmailKeySecret] = new string('m', 32),
        [TenantInstance] = "https://finobocustomers.ciamlogin.com/",
        [TenantId] = "79ec13bb-1404-4534-974b-c2770957ec00",
        [TenantClientId] = "7f8ceb95-16e8-45b3-9328-e78980664fe6",
        [TenantDomain] = "finobocustomers.onmicrosoft.com",
        [TenantNativeClientId] = "07f4d424-3dd5-48ca-ba7b-61ef2764fa3a",

        // Never parsed at start; only its presence is checked.
        [TenantCertificate] = "a-base64-pkcs12",
    };

    private static WebApplication Host(Dictionary<string, string?> settings)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = PlatformEnvironments.Test });

        // Cleared so a local appsettings file or an exported connection string cannot fill a removed key.
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(settings);

        // No port: these cases would contend on a bound socket.
        builder.WebHost.UseTestServer();
        builder.Services.AddVaultBackedConfigurationCheck();

        return builder.Build();
    }
}
