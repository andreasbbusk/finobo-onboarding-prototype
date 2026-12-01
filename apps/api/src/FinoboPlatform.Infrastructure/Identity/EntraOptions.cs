using System.Globalization;
using FinoboPlatform.Core;

namespace FinoboPlatform.Infrastructure.Identity;

/// <summary>The customers' external tenant, bound from <c>Entra:Customers</c>.</summary>
// Microsoft.Identity.Web binds the same section and ignores the keys it has no property for.
public sealed class EntraOptions
{
    /// <summary>Configuration section this binds from.</summary>
    public const string SectionName = "Entra";

    /// <summary>The customer subsection, whose absence leaves the customer scheme unregistered.</summary>
    public const string CustomersSectionName = $"{SectionName}:Customers";

    /// <summary>The staff subsection, whose absence leaves the staff scheme unregistered.</summary>
    public const string StaffSectionName = $"{SectionName}:Staff";

    /// <summary>The API's own scope on its App ID URI, which a customer session is granted.</summary>
    private const string ApiScope = "Finobo.ReadWrite";

    /// <summary>Authority host with its trailing slash, such as <c>https://tenant.ciamlogin.com/</c>.</summary>
    public string? Instance { get; set; }

    /// <summary>The tenant's object id.</summary>
    public string? TenantId { get; set; }

    /// <summary>The API registration's client id: token audience, scope root and Graph client.</summary>
    public string? ClientId { get; set; }

    /// <summary>The tenant's primary domain, which is the native-authentication path segment.</summary>
    public string? Domain { get; set; }

    /// <summary>The public client registration used for native authentication, which accepts only a public client.</summary>
    public string? NativeClientId { get; set; }

    /// <summary>The Graph credential's certificate as base64 PKCS#12, read from the vault.</summary>
    public string? GraphCertificate { get; set; }

    /// <summary>How long one native-authentication request may take before it counts as unreachable.</summary>
    public TimeSpan NativeAuthenticationTimeout { get; set; } = Timeouts.EntraNativeAuthentication;

    /// <summary>Whether every value a live tenant needs is present.</summary>
    public bool IsComplete =>
        Filled(Instance) && Filled(TenantId) && Filled(ClientId) && Filled(Domain) && Filled(NativeClientId);

    /// <summary>The public client registration the API acts as on a customer's behalf.</summary>
    /// <exception cref="InvalidOperationException">The section is incomplete.</exception>
    public string NativeClient => Required(NativeClientId);

    /// <summary>The issuer a local account's email identity is recorded against.</summary>
    /// <exception cref="InvalidOperationException">The section is incomplete.</exception>
    public string LocalIdentityIssuer => Required(Domain);

    /// <summary>The root every native-authentication call hangs off.</summary>
    /// <exception cref="InvalidOperationException">The section is incomplete.</exception>
    public Uri NativeAuthenticationAddress =>
        new(string.Create(CultureInfo.InvariantCulture, $"{Required(Instance)}{Required(Domain)}/"));

    /// <summary>The scope a customer session is minted for.</summary>
    /// <exception cref="InvalidOperationException">The section is incomplete.</exception>
    public string SessionScope =>
        string.Create(CultureInfo.InvariantCulture, $"openid offline_access api://{Required(ClientId)}/{ApiScope}");

    private static bool Filled(string? value) => !string.IsNullOrWhiteSpace(value);

    private static string Required(string? value) =>
        Filled(value)
            ? value!
            : throw new InvalidOperationException(
                $"The {CustomersSectionName} section is incomplete, so no tenant address can be built.");
}
