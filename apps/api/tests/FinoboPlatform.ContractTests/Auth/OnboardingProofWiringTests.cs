using FinoboPlatform.Api;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Api.Modules.Otp;
using FinoboPlatform.Api.Sms;
using FinoboPlatform.Api.Telemetry;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.Proofs;
using FinoboPlatform.Core.Modules.Otp;
using FinoboPlatform.Core.Modules.Otp.Interfaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.ContractTests.Auth;

/// <summary>
/// How the proof codec reaches the three ports that need it: a correct codec nothing registers
/// leaves every OTP and phone-verified route answering 500.
/// </summary>
public sealed class OnboardingProofWiringTests
{
    private const string Secret = "a-secret-at-least-thirty-two-characters";

    [Fact]
    public void Serves_all_three_ports_from_one_codec()
    {
        using var host = Host(Production, (OnboardingProofSecret, Secret));

        var codec = host.Services.GetRequiredService<IOtpChallengeCodec>();

        Assert.Same(codec, host.Services.GetRequiredService<IPhoneVerifiedProofReader>());
        Assert.Same(codec, host.Services.GetRequiredService<IPhoneVerifiedProofWriter>());
    }

    [Fact]
    public void Round_trips_a_proof_across_the_writer_and_reader_ports()
    {
        using var host = Host(Production, (OnboardingProofSecret, Secret));
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(1767225600);

        var token = host.Services
            .GetRequiredService<IPhoneVerifiedProofWriter>()
            .Write(new PhoneVerifiedProof("+4522334455", expiresAt));

        var proof = host.Services.GetRequiredService<IPhoneVerifiedProofReader>().Read(token);

        Assert.NotNull(proof);
        Assert.Equal("+4522334455", proof.Phone);
        Assert.Equal(expiresAt, proof.ExpiresAt);
    }

    [Fact]
    public void Satisfies_the_otp_module_factory_on_a_fully_wired_host()
    {
        using var host = OtpModuleHost(Production, (OnboardingProofSecret, Secret));
        using var scope = host.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<OtpService>());
    }

    [Fact]
    public void Builds_a_host_with_no_secret_rather_than_refusing_to_start()
    {
        using var host = Host(Production);

        Assert.Null(host.Services.GetService<IOtpChallengeCodec>());
        Assert.Null(host.Services.GetService<IPhoneVerifiedProofReader>());
        Assert.Null(host.Services.GetService<IPhoneVerifiedProofWriter>());
    }

    [Theory]
    [InlineData(PlatformEnvironments.Test, true)]
    [InlineData("Development", true)]
    [InlineData("Staging", false)]
    [InlineData(Production, false)]
    public void Falls_back_to_the_proxy_secret_only_in_development_and_test(
        string environment,
        bool expected)
    {
        using var host = Host(environment, (TrustedProxySecret, Secret));

        Assert.Equal(expected, host.Services.GetService<IPhoneVerifiedProofReader>() is not null);
    }

    [Fact]
    public void Prefers_the_configured_secret_over_the_fallback()
    {
        using var host = Host(
            PlatformEnvironments.Test,
            (OnboardingProofSecret, Secret),
            (TrustedProxySecret, $"{Secret}-proxy"));

        var token = host.Services
            .GetRequiredService<IPhoneVerifiedProofWriter>()
            .Write(new PhoneVerifiedProof("+4522334455", DateTimeOffset.FromUnixTimeSeconds(1767225600)));

        Assert.Equal("+4522334455", new OnboardingProofCodec(Secret).ReadProof(token)?.Phone);
        Assert.Null(new OnboardingProofCodec($"{Secret}-proxy").ReadProof(token));
    }

    private const string Production = "Production";

    private static string OnboardingProofSecret =>
        $"{OnboardingProofOptions.SectionName}:{nameof(OnboardingProofOptions.Secret)}";

    private static string TrustedProxySecret =>
        $"{TrustedProxyOptions.SectionName}:{nameof(TrustedProxyOptions.Secret)}";

    /// <summary>A host wired the way <c>Program.cs</c> wires identity, and no more.</summary>
    private static WebApplication Host(string environment, params (string Key, string Value)[] settings) =>
        IdentityBuilder(environment, settings).Build();

    /// <summary>The same, plus the OTP module and the analytics and SMS ports it needs.</summary>
    private static WebApplication OtpModuleHost(
        string environment,
        params (string Key, string Value)[] settings)
    {
        var builder = IdentityBuilder(environment, settings);

        builder.AddPlatformAnalytics();
        builder.AddPlatformSms();
        builder.AddOtpModule();

        return builder.Build();
    }

    private static WebApplicationBuilder IdentityBuilder(
        string environment,
        (string Key, string Value)[] settings)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = environment });

        builder.Configuration.AddInMemoryCollection(
            [.. settings.Select(setting => KeyValuePair.Create<string, string?>(setting.Key, setting.Value))]);

        builder.AddPlatformIdentity();

        return builder;
    }
}
