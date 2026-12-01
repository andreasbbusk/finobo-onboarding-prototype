using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.Proofs;
using FinoboPlatform.Core.Modules.Otp.Interfaces;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinoboPlatform.Api.Auth;

/// <summary>Wires request identity, auth schemes and the customer tenant. See <c>docs/api/shared/auth-guards.md</c>.</summary>
internal static class PlatformIdentityStartup
{
    /// <summary>Registers the identity contexts, the schemes and policies, and the customer tenant.</summary>
    internal static void AddPlatformIdentity(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        AddRequestIdentity(builder.Services);
        AddOnboardingProof(builder);
        builder.AddPlatformAuthentication();
    }

    /// <summary>Registers the onboarding HMAC codec when a secret is configured. See <c>docs/api/shared/proof-chain.md</c>.</summary>
    private static void AddOnboardingProof(WebApplicationBuilder builder)
    {
        if (ProofSecret(builder) is not { Length: > 0 } secret)
        {
            return;
        }

        // One instance behind all three ports, and registered as a built instance rather
        // than by type so ValidateOnBuild has nothing to construct.
        var codec = new OnboardingProofCodec(secret);

        builder.Services.AddSingleton<IOtpChallengeCodec>(codec);
        builder.Services.AddSingleton<IPhoneVerifiedProofReader>(codec);
        builder.Services.AddSingleton<IPhoneVerifiedProofWriter>(codec);
    }

    /// <summary>The proof secret, falling back to the trusted-proxy secret in Development and Test.</summary>
    private static string? ProofSecret(WebApplicationBuilder builder)
    {
        var configured = builder.Configuration
            .GetSection(OnboardingProofOptions.SectionName)
            .Get<OnboardingProofOptions>()
            ?.Secret
            ?.Trim();

        if (configured is { Length: > 0 })
        {
            return configured;
        }

        var environment = builder.Environment;

        // Development and Test only: elsewhere one secret would span two unrelated trust
        // boundaries, the proxy and the proof chain.
        return environment.IsDevelopment() || environment.IsEnvironment(PlatformEnvironments.Test)
            ? builder.Configuration[$"{TrustedProxyOptions.SectionName}:{nameof(TrustedProxyOptions.Secret)}"]?.Trim()
            : null;
    }

    private static void AddRequestIdentity(IServiceCollection services)
    {
        // One instance per request under two names: modules see the read-only interface,
        // the seam that fills it in asks for the concrete type.
        services.AddScoped<PhoneVerifiedProofContext>();
        services.AddScoped<IPhoneVerifiedProofContext>(
            scope => scope.GetRequiredService<PhoneVerifiedProofContext>());

        services.TryAddSingleton(TimeProvider.System);
    }
}
