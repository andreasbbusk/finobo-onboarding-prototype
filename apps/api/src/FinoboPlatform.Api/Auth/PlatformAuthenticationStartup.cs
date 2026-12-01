using FinoboPlatform.Api.Auth.Requirements;
using FinoboPlatform.Api.Auth.Schemes;
using FinoboPlatform.Core.Auth.Callers;
using FinoboPlatform.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Identity.Web;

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

    private static void AddSchemes(WebApplicationBuilder builder)
    {
        var authentication = builder.Services
            .AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, ServiceTokenSchemeHandler>(
                PlatformAuthenticationSchemes.ServiceToken,
                configureOptions: null);

        AddTenantScheme(builder, authentication, EntraOptions.CustomersSectionName, PlatformAuthenticationSchemes.Customers);
        AddTenantScheme(builder, authentication, EntraOptions.StaffSectionName, PlatformAuthenticationSchemes.Staff);

        EstablishCallerFrom(builder.Services, PlatformAuthenticationSchemes.Customers);
    }

    /// <summary>Registers one tenant's bearer scheme, and nothing at all where its section is absent.</summary>
    private static void AddTenantScheme(
        WebApplicationBuilder builder,
        AuthenticationBuilder authentication,
        string section,
        string scheme)
    {
        if (!builder.Configuration.GetSection(section).GetChildren().Any())
        {
            return;
        }

        // The issuer comes from the tenant's metadata: an external tenant publishes its GUID
        // as the issuer host, not the documented form.
        authentication.AddMicrosoftIdentityWebApi(builder.Configuration, section, scheme);
    }

    private static void AddPolicies(IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy(PlatformPolicies.Authenticated, policy => Customer(policy))

            // No scheme: the proof is a signed cookie and a pre-account caller has no session.
            .AddPolicy(
                PlatformPolicies.PhoneVerifiedProof,
                policy => policy.AddRequirements(new PhoneVerifiedProofRequirement()))
            .AddPolicy(
                PlatformPolicies.ServiceToken,
                policy => policy
                    .AddAuthenticationSchemes(PlatformAuthenticationSchemes.ServiceToken)
                    .RequireAuthenticatedUser());

        AddRequirementHandlers(services);
    }

    // On every customer policy, so no route can opt out of the floor (D153).
    private static AuthorizationPolicyBuilder Customer(AuthorizationPolicyBuilder policy) =>
        policy
            .AddAuthenticationSchemes(PlatformAuthenticationSchemes.Customers)
            .RequireAuthenticatedUser()
            .AddRequirements(new RevocationFloorRequirement());

    // Handlers must take no constructor dependencies: every registered handler is constructed
    // on every authorized request, so a dependency would break hosts that lack it.
    private static void AddRequirementHandlers(IServiceCollection services)
    {
        services.AddScoped<IAuthorizationHandler, PhoneVerifiedProofRequirementHandler>();
        services.AddScoped<IAuthorizationHandler, RevocationFloorRequirementHandler>();
    }

    // Chained, not replaced: Microsoft.Identity.Web's handler refuses a token with neither scope nor role.
    private static void EstablishCallerFrom(IServiceCollection services, string scheme) =>
        services.Configure<JwtBearerOptions>(scheme, options =>
        {
            options.Events ??= new JwtBearerEvents();
            var validated = options.Events.OnTokenValidated;

            options.Events.OnTokenValidated = async context =>
            {
                await validated(context);
                Establish(context);
            };
        });

    private static void Establish(TokenValidatedContext context)
    {
        if (context.Principal?.GetObjectId() is not { } objectId
            || !Guid.TryParse(objectId, out var accountId)
            || BearerToken.Presented(context.Request) is not { } presented)
        {
            return;
        }

        context.HttpContext.RequestServices
            .GetRequiredService<AuthContext>()
            .Establish(new AuthenticatedCaller(
                new AuthenticatedUser(accountId, context.Principal.FindFirst(ClaimConstants.PreferredUserName)?.Value),
                presented));
    }
}
