using System.Net;
using System.Text;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.Proofs;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.ContractTests.Architecture;

/// <summary>
/// The real composition root mounts the platform pipeline, asserted against <c>Program.cs</c>,
/// which could otherwise omit <c>UsePlatformAuthorization</c> with every other test green. The
/// route reads no identity, so it does not fail closed by itself.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class PipelineCompositionTests
{
    /// <summary>The number the proof carries. Nothing on this route reads it.</summary>
    private const string ProofPhone = "+4522334455";

    private static readonly Dictionary<string, string?> ProofConfigured = new(StringComparer.Ordinal)
    {
        [$"{OnboardingProofOptions.SectionName}:{nameof(OnboardingProofOptions.Secret)}"] =
            "pipeline-composition-onboarding-proof-secret",
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_composition_root_mounts_the_guards()
    {
        await using var host = PlatformApiHost.Start(ProofConfigured);

        using var response = await SendAsync(host, proof: null);

        // The status first: an unmounted guard answers 200, and parsing an envelope out of that fails
        // with a parse error instead of saying what happened.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal("forbidden", envelope.Code);
        Assert.Equal(AuthMessages.PhoneVerificationRequired, envelope.Message);
    }

    [Fact]
    public async Task The_same_request_is_served_once_it_carries_the_proof()
    {
        // The route resolves the enrichment cache, the bank list, the case writes and the household, which only a
        // connection string backs.
        await using var host = PlatformApiHost.Start(
            ProofConfigured,
            services: services => services
                .AddSingleton<IEnrichmentCache, ScriptedEnrichmentCache>()
                .AddSingleton<IBankRepository, ScriptedBankRepository>()
                .AddSingleton<IPersonProvisioner>(new ScriptedPersonProvisioner(Guid.NewGuid()))
                .AddSingleton<IOnboardingRepository, ScriptedOnboardingRepository>()
                .AddSingleton<IHouseholdRepository, ScriptedHouseholdRepository>()
                .AddSingleton<ICalculatorRunner, RecordingCalculatorRunner>());

        using var response = await SendAsync(host, MintProof(host));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_composition_root_runs_the_limiter_ahead_of_the_guards()
    {
        await using var host = PlatformApiHost.Start(ProofConfigured);

        var ipLimit = Assert.IsType<int>(RateLimits.OnboardingCalculation.IpPermitLimit);

        for (var attempt = 0; attempt < ipLimit; attempt++)
        {
            using var refused = await SendAsync(host, proof: null);
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }

        using var exhausted = await SendAsync(host, proof: null);

        Assert.Equal(HttpStatusCode.TooManyRequests, exhausted.StatusCode);
    }

    /// <summary>A live proof, signed by the host's own codec.</summary>
    private static string MintProof(PlatformApiHost host) =>
        host.Services.GetRequiredService<IPhoneVerifiedProofWriter>()
            .Write(new PhoneVerifiedProof(ProofPhone, DateTimeOffset.UtcNow.AddMinutes(30)));

    /// <summary>
    /// The request, with the proof percent-encoded as <c>apps/web</c> sends it: its JSON payload is not
    /// legal cookie octets, and sent raw it reads as no cookie.
    /// </summary>
    /// <param name="proof">The token to present, or <see langword="null"/> for none.</param>
    private static async Task<HttpResponseMessage> SendAsync(PlatformApiHost host, string? proof)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, OnboardingApiHost.CalculatePath)
        {
            Content = new StringContent(RefinancingCalculatorBodies.Valid, Encoding.UTF8, "application/json"),
        };

        if (proof is not null)
        {
            request.Headers.TryAddWithoutValidation(
                "Cookie",
                $"{OnboardingCookies.PhoneVerified}={Uri.EscapeDataString(proof)}");
        }

        return await host.Client.SendAsync(request, Cancellation);
    }
}
