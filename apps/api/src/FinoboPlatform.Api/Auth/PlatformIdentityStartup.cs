using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Core.Auth.Callers;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.Proofs;
using FinoboPlatform.Core.Modules.Otp.Interfaces;
using FinoboPlatform.Core.ServiceTokens.Interfaces;
using FinoboPlatform.Core.ServiceTokens.Verification;
using FinoboPlatform.Infrastructure.Identity;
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
        AddServiceTokenVerifier(builder.Services);
        builder.AddPlatformAuthentication();
        AddCustomerTenant(builder);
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
        services.AddScoped<AuthContext>();
        services.AddScoped<IAuthContext>(scope => scope.GetRequiredService<AuthContext>());

        services.AddScoped<PhoneVerifiedProofContext>();
        services.AddScoped<IPhoneVerifiedProofContext>(
            scope => scope.GetRequiredService<PhoneVerifiedProofContext>());

        services.TryAddSingleton(TimeProvider.System);
    }

    // A factory because the verifier's repository exists only with a connection string. No
    // store here can write a token; minting and revoking are the CLI's (docs/service-tokens.md).
    private static void AddServiceTokenVerifier(IServiceCollection services) =>
        services.AddScoped(scope => new ServiceTokenVerifier(
            scope.GetRequiredService<IServiceTokenVerificationStore>(),
            scope.GetRequiredService<TimeProvider>(),
            scope.GetRequiredService<ILogger<ServiceTokenVerifier>>()));

    // Either empty or complete, so a half-configured tenant fails at startup, not on first sign-in.
    /// <exception cref="InvalidOperationException">The section is present and incomplete.</exception>
    private static void AddCustomerTenant(WebApplicationBuilder builder)
    {
        var section = builder.Configuration.GetSection(EntraOptions.CustomersSectionName);
        if (!section.GetChildren().Any())
        {
            return;
        }

        var options = section.Get<EntraOptions>() ?? new EntraOptions();
        if (!options.IsComplete)
        {
            throw new InvalidOperationException(
                $"The {EntraOptions.CustomersSectionName} section is present and incomplete. It needs " +
                $"{nameof(EntraOptions.Instance)}, {nameof(EntraOptions.TenantId)}, " +
                $"{nameof(EntraOptions.ClientId)}, {nameof(EntraOptions.Domain)} and " +
                $"{nameof(EntraOptions.NativeClientId)}.");
        }

        RequireLocalGraphCertificate(builder.Environment, options);

        builder.Services.AddPlatformEntra(options);
    }

    // Development only: VaultBackedConfigurationStartupCheck covers deployed revisions.
    /// <exception cref="InvalidOperationException">The host runs in Development without the certificate.</exception>
    private static void RequireLocalGraphCertificate(IHostEnvironment environment, EntraOptions options)
    {
        if (!environment.IsDevelopment() || !string.IsNullOrWhiteSpace(options.GraphCertificate))
        {
            return;
        }

        throw new InvalidOperationException(
            $"{GraphCertificateKey} is empty, and without it every auth endpoint answers 500. Fetch the " +
            "dev tenant's certificate on the VPN, after az login, and put it in appsettings.Development.json: " +
            "az keyvault secret show --vault-name kv-dev-plat-finobo " +
            "--name Entra--Customers--GraphCertificate --query value -o tsv");
    }

    private static string GraphCertificateKey =>
        $"{EntraOptions.CustomersSectionName}:{nameof(EntraOptions.GraphCertificate)}";
}
