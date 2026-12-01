using FinoboPlatform.Api.Auth.Schemes;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>A stand-in for the workforce tenant, which has no registration yet (D125, D133).</summary>
internal static class SyntheticStaff
{
    private static readonly Guid TenantIdentifier = Guid.Parse("8d9aec19-5e7b-4ea8-9ca0-f6f636b5ad14");

    private static readonly Guid ApiClientId = Guid.Parse("6c05a3f8-14be-4d27-9a6b-0e83f5c21d97");

    /// <summary>The tenant that signs every staff token these tests present.</summary>
    internal static SyntheticTenant Tenant { get; } = new(TenantIdentifier, ApiClientId);

    /// <summary>Puts the staff section in configuration, before the schemes are registered.</summary>
    internal static void Configure(WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Configuration.AddInMemoryCollection(Tenant.Settings(EntraOptions.StaffSectionName));
    }

    /// <summary>Points the registered staff scheme at this tenant's document.</summary>
    internal static void Serve(WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.PostConfigure<JwtBearerOptions>(
            PlatformAuthenticationSchemes.Staff,
            options =>
            {
                options.ConfigurationManager = Tenant.DocumentFor(options.Authority);
                options.TokenValidationParameters.IssuerValidator = null;
                options.TokenValidationParameters.ValidIssuer = Tenant.Issuer;
            });
    }

    /// <summary>Runs <paramref name="token"/> through the staff scheme directly, since no route names it yet.</summary>
    internal static async Task<AuthenticateResult> AuthenticateAsync(AuthProbeHost host, string token)
    {
        ArgumentNullException.ThrowIfNull(host);

        await using var scope = host.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Headers.Authorization = $"Bearer {token}";

        return await context.AuthenticateAsync(PlatformAuthenticationSchemes.Staff);
    }
}
