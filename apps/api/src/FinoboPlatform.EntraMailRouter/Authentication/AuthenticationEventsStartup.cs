using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.Identity.Web;

namespace FinoboPlatform.EntraMailRouter.Authentication;

/// <summary>The bearer scheme and the policy every OTP send callout must pass.</summary>
internal static class AuthenticationEventsStartup
{
    /// <summary>Registers the validated options, the customer tenant's scheme and the caller policy.</summary>
    internal static void AddAuthenticationEvents(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        AddOptions(builder);
        AddScheme(builder);
        AddPolicy(builder.Services);
    }

    // ValidateOnStart, so a revision with a blank tenant or client id fails its startup probe.
    private static void AddOptions(WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton<IValidateOptions<AuthenticationEventsOptions>, AuthenticationEventsOptionsValidator>();
        builder.Services
            .AddOptions<AuthenticationEventsOptions>()
            .Bind(builder.Configuration.GetSection(AuthenticationEventsOptions.SectionName))
            .ValidateOnStart();
    }

    private static void AddScheme(WebApplicationBuilder builder)
    {
        // The issuer comes from the tenant's metadata, which publishes the tenant GUID as its host.
        builder.Services
            .AddAuthentication()
            .AddMicrosoftIdentityWebApi(
                builder.Configuration,
                AuthenticationEventsOptions.SectionName,
                AuthenticationEventsCaller.Scheme);

        // The service's token carries neither a scope nor a role, which Microsoft.Identity.Web refuses by default.
        builder.Services.Configure<MicrosoftIdentityOptions>(
            AuthenticationEventsCaller.Scheme,
            options => options.AllowWebApiToBeAuthorizedByACL = true);

        builder.Services
            .AddOptions<JwtBearerOptions>(AuthenticationEventsCaller.Scheme)
            .Configure<IOptions<AuthenticationEventsOptions>>((bearer, events) =>
                bearer.TokenValidationParameters.ValidAudiences = [events.Value.ClientId, events.Value.AppIdUri]);
    }

    private static void AddPolicy(IServiceCollection services) =>
        services.AddAuthorizationBuilder()
            .AddPolicy(
                AuthenticationEventsCaller.Policy,
                policy => policy
                    .AddAuthenticationSchemes(AuthenticationEventsCaller.Scheme)
                    .RequireAuthenticatedUser()
                    .RequireAssertion(context => IsAuthenticationEventsService(context.User)));

    // Other apps in the tenant can obtain a token for this audience; only the service may call.
    private static bool IsAuthenticationEventsService(ClaimsPrincipal caller) =>
        caller.HasClaim(AuthenticationEventsCaller.AuthorizedPartyClaim, AuthenticationEventsCaller.ServiceAppId)
        || caller.HasClaim(AuthenticationEventsCaller.AppIdClaim, AuthenticationEventsCaller.ServiceAppId);
}
