using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// A tenant a test can sign tokens for, served in-process so the scheme runs its real validation.
/// Its issuer is shaped like the external tenant's so the library takes the same path.
/// </summary>
internal sealed class SyntheticTenant : IDisposable
{
    /// <summary>The authority host, in the form an external tenant publishes.</summary>
    internal const string Instance = "https://finobotest.ciamlogin.com/";

    /// <summary>The tenant's primary domain, which native authentication uses as a path segment.</summary>
    internal const string Domain = "finobotest.onmicrosoft.com";

    /// <summary>The scope a customer token carries.</summary>
    internal const string Scope = "Finobo.Read Finobo.ReadWrite";

    private const string KeyId = "finobo-synthetic-key";

    private readonly RSA _key = RSA.Create(2048);

    /// <summary>Builds a tenant with its own signing key.</summary>
    /// <param name="tenantId">Also the issuer host.</param>
    /// <param name="clientId">The API registration a token is minted for.</param>
    internal SyntheticTenant(Guid tenantId, Guid clientId)
    {
        TenantId = tenantId;
        ClientId = clientId;
    }

    /// <summary>The tenant's object id.</summary>
    internal Guid TenantId { get; }

    /// <summary>The API registration whose bare client id a token's audience is.</summary>
    internal Guid ClientId { get; }

    /// <summary>What this tenant's tokens carry as <c>iss</c>, and its document publishes.</summary>
    internal string Issuer =>
        string.Create(CultureInfo.InvariantCulture, $"https://{TenantId}.ciamlogin.com/{TenantId}/v2.0");

    /// <summary>The library's own configuration manager, over an in-process transport.</summary>
    internal IConfigurationManager<OpenIdConnectConfiguration> DocumentFor(string? authority) =>
        new ConfigurationManager<OpenIdConnectConfiguration>(
            $"{authority?.TrimEnd('/')}/.well-known/openid-configuration",
            new OpenIdConnectConfigurationRetriever(),
            new HttpDocumentRetriever(new HttpClient(MetadataBefore(next: null))));

    /// <summary>This tenant's two documents, with everything else passed on.</summary>
    /// <param name="next"><see langword="null"/> answers 404.</param>
    internal HttpMessageHandler MetadataBefore(HttpMessageHandler? next) =>
        new MetadataHandler(Document(), Keys(), next);

    /// <summary>The configuration a scheme binds to reach this tenant.</summary>
    /// <param name="section">Such as <c>Entra:Customers</c>.</param>
    internal IEnumerable<KeyValuePair<string, string?>> Settings(string section) =>
    [
        new($"{section}:Instance", Instance),
        new($"{section}:TenantId", TenantId.ToString()),
        new($"{section}:ClientId", ClientId.ToString()),
        new($"{section}:Domain", Domain),
        new($"{section}:NativeClientId", Guid.Empty.ToString()),
    ];

    /// <summary>A signed access token for one account.</summary>
    /// <param name="username">Published as <c>preferred_username</c>; the tenant mints no <c>email</c> claim.</param>
    /// <param name="scope"><see langword="null"/> mints a token carrying neither a scope nor a role.</param>
    /// <param name="dated">False to omit the <c>iat</c> claim.</param>
    /// <param name="additionalClaims">Further claims by name, such as an app-only token's <c>azp</c>.</param>
    internal string Mint(
        Guid accountId,
        string? username = null,
        string? audience = null,
        string? issuer = null,
        string? scope = Scope,
        DateTime? expires = null,
        DateTime? issuedAt = null,
        bool dated = true,
        IReadOnlyDictionary<string, string>? additionalClaims = null)
    {
        var claims = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["oid"] = accountId.ToString(),
            ["sub"] = accountId.ToString(),
            ["tid"] = TenantId.ToString(),
            ["ver"] = "2.0",
        };

        Add(claims, "preferred_username", username);
        Add(claims, "scp", scope);

        foreach (var (name, value) in additionalClaims ?? new Dictionary<string, string>())
        {
            Add(claims, name, value);
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer ?? Issuer,
            Audience = audience ?? ClientId.ToString(),
            Claims = claims,
            NotBefore = DateTime.UtcNow.AddMinutes(-1),
            Expires = expires ?? DateTime.UtcNow.AddMinutes(30),
            IssuedAt = issuedAt,
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.RsaSha256),
        };

        return dated
            ? new JsonWebTokenHandler().CreateToken(descriptor)
            : new JsonWebTokenHandler().CreateToken(Undated(descriptor), descriptor.SigningCredentials);
    }

    /// <inheritdoc/>
    public void Dispose() => _key.Dispose();

    // Hand-written payload: the descriptor overload always stamps an iat.
    private static string Undated(SecurityTokenDescriptor descriptor)
    {
        var payload = new JsonObject
        {
            ["iss"] = descriptor.Issuer,
            ["aud"] = descriptor.Audience,
            ["nbf"] = EpochTime.GetIntDate(descriptor.NotBefore!.Value),
            ["exp"] = EpochTime.GetIntDate(descriptor.Expires!.Value),
        };

        foreach (var (name, value) in descriptor.Claims)
        {
            payload[name] = value.ToString();
        }

        return payload.ToJsonString();
    }

    private RsaSecurityKey SigningKey => new(_key) { KeyId = KeyId };

    private static void Add(Dictionary<string, object> claims, string name, string? value)
    {
        if (value is { Length: > 0 })
        {
            claims[name] = value;
        }
    }

    private string Document() => new JsonObject
    {
        ["issuer"] = Issuer,
        ["jwks_uri"] = JwksAddress,
        ["authorization_endpoint"] = $"{Instance}{TenantId}/oauth2/v2.0/authorize",
        ["token_endpoint"] = $"{Instance}{TenantId}/oauth2/v2.0/token",
        ["response_types_supported"] = new JsonArray("code", "id_token", "token"),
        ["subject_types_supported"] = new JsonArray("pairwise"),
        ["id_token_signing_alg_values_supported"] = new JsonArray("RS256"),
    }.ToJsonString();

    private string JwksAddress =>
        string.Create(CultureInfo.InvariantCulture, $"{Instance}{TenantId}/discovery/v2.0/keys");

    private string Keys()
    {
        var parameters = _key.ExportParameters(includePrivateParameters: false);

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

    /// <summary>Answers the two documents a bearer scheme fetches, and passes the rest on.</summary>
    private sealed class MetadataHandler(string document, string keys, HttpMessageHandler? next) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;

            var body = path.EndsWith("/.well-known/openid-configuration", StringComparison.Ordinal) ? document
                : path.EndsWith("/discovery/v2.0/keys", StringComparison.Ordinal) ? keys
                : null;

            if (body is null)
            {
                return next is null
                    ? new HttpResponseMessage(HttpStatusCode.NotFound)
                    : await new HttpMessageInvoker(next, disposeHandler: false)
                        .SendAsync(request, cancellationToken);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
            };
        }
    }
}
