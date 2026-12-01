using FinoboPlatform.Api.Auth.Requirements;
using Microsoft.AspNetCore.Authorization;

namespace FinoboPlatform.Api.Auth;

/// <summary>Bearer schemes and authorization policies. See <c>docs/api/shared/auth-guards.md</c>.</summary>
internal static class PlatformAuthenticationStartup
{
    /// <summary>Registers the schemes, the policies and the refusal shape.</summary>
    internal static void AddPlatformAuthentication(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        AddSchemes(builder);
        AddPolicies(builder.Services);

        // Every refusal must leave as an exception so it reaches the error envelope.
        builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, PlatformAuthorizationResultHandler>();
    }

    /// <summary>Mounts authentication and authorization.</summary>
    // Called explicitly: otherwise WebApplication mounts both ahead of all user middleware,
    // outside the error envelope and the limiter.
    internal static void UsePlatformAuthorization(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseAuthentication();
        app.UseAuthorization();
    }

    // No scheme: the only guard is the phone-verified proof, a signed cookie its requirement handler reads.
    private static void AddSchemes(WebApplicationBuilder builder) => builder.Services.AddAuthentication();

    private static void AddPolicies(IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy(
                PlatformPolicies.PhoneVerifiedProof,
                policy => policy.AddRequirements(new PhoneVerifiedProofRequirement()));

        // Handlers must take no constructor dependencies: every registered handler is constructed
        // on every authorized request, so a dependency would break hosts that lack it.
        services.AddScoped<IAuthorizationHandler, PhoneVerifiedProofRequirementHandler>();
    }
}
