using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Azure.Security.KeyVault.Secrets;
using FinoboPlatform.Api;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Api.Modules.Meetings;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.Email;
using FinoboPlatform.Infrastructure.HubSpot;
using FinoboPlatform.Infrastructure.Identity;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using FinoboPlatform.Infrastructure.Sms;
using FinoboPlatform.Infrastructure.Telemetry.PostHog;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.ContractTests.Architecture;

/// <summary>
/// Vault secret names against the sections that bind them. A secret named for
/// the value it holds binds nothing.
/// </summary>
// The Sentry case builds a host, and building one replaces the SDK's process-global hub.
[Collection(PlatformHostSuite.Name)]
public sealed class VaultSecretNameTests
{
    /// <summary>The secrets seeded in each environment's vault, in the vault's spelling.</summary>
    private static readonly string[] SeededSecrets =
    [
        "TrustedProxy--Secret",
        "OnboardingProof--Secret",
        "InMobile--ApiKey",
        "Resend--ApiKey",
        "Raadtilbolig--CognitoClientSecret",
        "Analytics--ProjectToken",
        "HubSpot--AccessToken",
        "Meetings--EmailKeySecret",
        "Sentry--Dsn",
        "Entra--Customers--GraphCertificate",
    ];

    [Fact]
    public void Names_every_seeded_secret_after_the_section_and_property_that_binds_it()
    {
        Assert.Equal(SeededSecrets, BindingNames());
    }

    [Fact]
    public void Binds_every_seeded_secret_onto_a_key_the_host_reads()
    {
        // Asked of the library: a custom manager would silently rename every key.
        var manager = new KeyVaultSecretManager();

        Assert.Equal(
            [.. SeededSecrets.Select(secret => secret.Replace("--", ":", StringComparison.Ordinal))],
            SeededSecrets.Select(secret => manager.GetKey(new KeyVaultSecret(secret, "value"))));
    }

    [Fact]
    public void Binds_the_sentry_dsn_from_the_section_that_secret_names()
    {
        const string Dsn = "https://key@o0.ingest.sentry.io/1";
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = PlatformEnvironments.Test });

        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(
            [KeyValuePair.Create<string, string?>($"Sentry:{nameof(SentryAspNetCoreOptions.Dsn)}", Dsn)]);
        builder.AddPlatformSentry();

        using var host = builder.Build();

        Assert.Equal(Dsn, host.Services.GetRequiredService<IOptions<SentryAspNetCoreOptions>>().Value.Dsn);
    }

    private static IEnumerable<string> BindingNames() =>
    [
        SecretName(TrustedProxyOptions.SectionName, nameof(TrustedProxyOptions.Secret)),
        SecretName(OnboardingProofOptions.SectionName, nameof(OnboardingProofOptions.Secret)),
        SecretName(InMobileOptions.SectionName, nameof(InMobileOptions.ApiKey)),
        SecretName(ResendOptions.SectionName, nameof(ResendOptions.ApiKey)),
        SecretName(RaadtilboligOptions.SectionName, nameof(RaadtilboligOptions.CognitoClientSecret)),
        SecretName(AnalyticsOptions.SectionName, nameof(AnalyticsOptions.ProjectToken)),
        SecretName(HubSpotOptions.SectionName, nameof(HubSpotOptions.AccessToken)),
        SecretName(MeetingsOptions.SectionName, nameof(MeetingsOptions.EmailKeySecret)),

        // Sentry publishes no section-name constant; the test below pins the string.
        SecretName("Sentry", nameof(SentryAspNetCoreOptions.Dsn)),

        // Two levels deep, so the section constant's own separator becomes the vault's.
        SecretName(
            EntraOptions.CustomersSectionName.Replace(":", "--", StringComparison.Ordinal),
            nameof(EntraOptions.GraphCertificate)),
    ];

    private static string SecretName(string section, string key) => $"{section}--{key}";
}
