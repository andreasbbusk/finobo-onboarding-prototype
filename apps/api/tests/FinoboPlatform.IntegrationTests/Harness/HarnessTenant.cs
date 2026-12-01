using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Auth.Schemes;
using FinoboPlatform.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>A customer tenant this assembly signs tokens for, so a host on real Postgres gets a caller without a live directory.</summary>
internal static class HarnessTenant
{
    private const string Instance = "https://finoboharness.ciamlogin.com/";

    private const string KeyId = "finobo-harness-key";

    private static readonly Guid TenantId = Guid.Parse("5e1a7c30-9d24-4b8f-a016-3c7e5b92d4f1");

    private static readonly Guid ClientId = Guid.Parse("2f6d8b45-71c3-4a92-8e50-9b1d3f6a72c8");

    private static readonly RSA Key = RSA.Create(2048);

    /// <summary>What this tenant's tokens carry as <c>iss</c>, and its document publishes.</summary>
    private static string Issuer =>
        string.Create(CultureInfo.InvariantCulture, $"https://{TenantId}.ciamlogin.com/{TenantId}/v2.0");

    /// <summary>Registers the platform's identity wiring against this tenant instead of a live one.</summary>
    internal static void AddPlatformIdentityAgainstTheHarnessTenant(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Configuration.AddInMemoryCollection(Settings());
        builder.AddPlatformIdentity();

        // The library's issuer validator fetches the tenant's document over its own HttpClient,
        // which an invented tenant cannot answer; every other check the scheme makes stays real.
        builder.Services.PostConfigure<JwtBearerOptions>(
            PlatformAuthenticationSchemes.Customers,
            options =>
            {
                options.ConfigurationManager = Document(options.Authority);
                options.TokenValidationParameters.IssuerValidator = null;
                options.TokenValidationParameters.ValidIssuer = Issuer;
            });
    }

    /// <summary>A signed access token naming <paramref name="accountId"/> as its <c>oid</c>.</summary>
    internal static string TokenFor(Guid accountId, string? username = null) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = ClientId.ToString(),
            Claims = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["oid"] = accountId.ToString(),
                ["sub"] = accountId.ToString(),
                ["tid"] = TenantId.ToString(),
                ["ver"] = "2.0",
                ["scp"] = "Finobo.ReadWrite",
                ["preferred_username"] = username ?? "harness@finobo.test",
            },
            NotBefore = DateTime.UtcNow.AddMinutes(-1),
            Expires = DateTime.UtcNow.AddMinutes(30),
            SigningCredentials = new SigningCredentials(
                new RsaSecurityKey(Key) { KeyId = KeyId },
                SecurityAlgorithms.RsaSha256),
        });

    private static IEnumerable<KeyValuePair<string, string?>> Settings() =>
    [
        new($"{EntraOptions.CustomersSectionName}:Instance", Instance),
        new($"{EntraOptions.CustomersSectionName}:TenantId", TenantId.ToString()),
        new($"{EntraOptions.CustomersSectionName}:ClientId", ClientId.ToString()),
        new($"{EntraOptions.CustomersSectionName}:Domain", "finoboharness.onmicrosoft.com"),
        new($"{EntraOptions.CustomersSectionName}:NativeClientId", Guid.Empty.ToString()),
    ];

    private static ConfigurationManager<OpenIdConnectConfiguration> Document(string? authority) =>
        new ConfigurationManager<OpenIdConnectConfiguration>(
            $"{authority?.TrimEnd('/')}/.well-known/openid-configuration",
            new OpenIdConnectConfigurationRetriever(),
            new HttpDocumentRetriever(new HttpClient(new MetadataHandler())));

    /// <summary>Answers the two documents the scheme fetches, without a socket.</summary>
    private sealed class MetadataHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;

            var body = path.EndsWith("/.well-known/openid-configuration", StringComparison.Ordinal) ? Discovery()
                : path.EndsWith("/discovery/v2.0/keys", StringComparison.Ordinal) ? Keys()
                : null;

            return Task.FromResult(body is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json"),
                });
        }

        private static string Discovery() => new JsonObject
        {
            ["issuer"] = Issuer,
            ["jwks_uri"] = $"{Instance}{TenantId}/discovery/v2.0/keys",
            ["id_token_signing_alg_values_supported"] = new JsonArray("RS256"),
        }.ToJsonString();

        private static string Keys()
        {
            var parameters = Key.ExportParameters(includePrivateParameters: false);

            return new JsonObject
            {
                ["keys"] = new JsonArray(new JsonObject
                {
                    ["kty"] = "RSA",
                    ["use"] = "sig",
                    ["alg"] = "RS256",
                    ["kid"] = KeyId,
                    ["n"] = Base64UrlEncoder.Encode(parameters.Modulus),
                    ["e"] = Base64UrlEncoder.Encode(parameters.Exponent),
                }),
            }.ToJsonString();
        }
    }
}
