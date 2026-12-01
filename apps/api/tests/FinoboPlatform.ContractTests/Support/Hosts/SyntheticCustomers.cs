using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Auth.Schemes;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>The customer tenant every host in this assembly authenticates against.</summary>
internal static class SyntheticCustomers
{
    private static readonly Guid TenantIdentifier = Guid.Parse("7d2f9b41-0c8e-4d5a-9b13-6f0a2c4e8d97");

    private static readonly Guid ApiClientId = Guid.Parse("3a91c6f5-27b4-4e08-9d6c-1f5b0e73a2c4");

    /// <summary>The tenant that signs every customer token these hosts present.</summary>
    internal static SyntheticTenant Tenant { get; } = new(TenantIdentifier, ApiClientId);

    /// <summary>Points a host's customer scheme at <see cref="Tenant"/>, in place of <c>AddPlatformIdentity</c>.</summary>
    internal static void AddPlatformIdentityAgainstTheSyntheticTenant(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Configuration.AddInMemoryCollection(Tenant.Settings(EntraOptions.CustomersSectionName));
        builder.AddPlatformIdentity();

        // Every customer policy reads the floor. A host scripting one registers it after this call.
        builder.Services.AddSingleton<IRevocationFloorReader>(new ScriptedRevocationFloor());

        // After the scheme: Microsoft.Identity.Web supplies its own ConfigurationManager and never
        // reads BackchannelHttpHandler, so replacing the manager is the only seam.
        builder.Services.PostConfigure<JwtBearerOptions>(
            PlatformAuthenticationSchemes.Customers,
            options =>
            {
                options.ConfigurationManager = Tenant.DocumentFor(options.Authority);

                // AadIssuerValidator cannot reach an invented tenant; an exact issuer is the same check.
                options.TokenValidationParameters.IssuerValidator = null;
                options.TokenValidationParameters.ValidIssuer = Tenant.Issuer;
            });
    }

    /// <summary>The handler behind every <c>HttpClient</c>: this tenant's documents, then <paramref name="other"/>.</summary>
    internal static HttpMessageHandler ServingBefore(HttpMessageHandler other) => Tenant.MetadataBefore(other);

    /// <summary>The same, with anything but the metadata answering 404.</summary>
    internal static HttpMessageHandler Serving() => Tenant.MetadataBefore(next: null);

    /// <summary>A token this tenant signed for <paramref name="accountId"/>.</summary>
    /// <param name="issuedAt">What it carries as <c>iat</c>, which the revocation floor reads.</param>
    internal static string TokenFor(Guid accountId, string? username = null, DateTime? issuedAt = null) =>
        Tenant.Mint(accountId, username, issuedAt: issuedAt);

    /// <summary>A valid token with no <c>iat</c> claim.</summary>
    internal static string UndatedTokenFor(Guid accountId, string? username = null) =>
        Tenant.Mint(accountId, username, dated: false);
}
