using System.Globalization;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.EntraMailRouter.Authentication;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>The tenant and app registration the Entra mail router is configured for, and the tokens a callout presents.</summary>
internal static class SyntheticAuthenticationEvents
{
    /// <summary>The router's host, which its App ID URI names.</summary>
    internal const string RouterHost = "ca-test-platform-mail.example.azurecontainerapps.io";

    private static readonly Guid TenantIdentifier = Guid.Parse("5c0e8a37-91d4-4b6f-a2e8-3d7f1b94c065");

    private static readonly Guid EventsClientId = Guid.Parse("b84f2d16-6a3e-4c91-8f07-e2d95a1c3b48");

    // The service principal behind an app-only token; nothing reads it.
    private static readonly Guid ServicePrincipalId = Guid.Parse("e1a7c3f9-2b58-4d06-9c4e-7f3a8b2d15c0");

    /// <summary>The customer tenant that signs every callout token.</summary>
    internal static SyntheticTenant Tenant { get; } = new(TenantIdentifier, EventsClientId);

    /// <summary>The registration's App ID URI, which a v1 token carries as its audience.</summary>
    internal static string AppIdUri =>
        string.Create(CultureInfo.InvariantCulture, $"api://{RouterHost}/{EventsClientId}");

    /// <summary>The settings the router binds to reach <see cref="Tenant"/>.</summary>
    internal static Dictionary<string, string?> Settings() =>
        new(StringComparer.Ordinal)
        {
            [Key(nameof(AuthenticationEventsOptions.Instance))] = SyntheticTenant.Instance,
            [Key(nameof(AuthenticationEventsOptions.TenantId))] = TenantIdentifier.ToString(),
            [Key(nameof(AuthenticationEventsOptions.ClientId))] = EventsClientId.ToString(),
            [Key(nameof(AuthenticationEventsOptions.AppIdUri))] = AppIdUri,
        };

    /// <summary>The configuration key for one of the router's settings.</summary>
    internal static string Key(string name) => $"{AuthenticationEventsOptions.SectionName}:{name}";

    /// <summary>A token the Authentication Events service would present.</summary>
    internal static string ServiceToken(string? audience = null, string? issuer = null) =>
        TokenObtainedBy(AuthenticationEventsCaller.AuthorizedPartyClaim, AuthenticationEventsCaller.ServiceAppId, audience, issuer);

    /// <summary>An app-only token, with neither scope nor role, naming the app that obtained it.</summary>
    /// <param name="claim"><c>azp</c> as a v2 token carries it, or <c>appid</c> as a v1 token does.</param>
    internal static string TokenObtainedBy(string claim, string appId, string? audience = null, string? issuer = null) =>
        Tenant.Mint(
            ServicePrincipalId,
            audience: audience,
            issuer: issuer,
            scope: null,
            additionalClaims: new Dictionary<string, string>(StringComparer.Ordinal) { [claim] = appId });
}
