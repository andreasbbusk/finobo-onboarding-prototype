namespace FinoboPlatform.EntraMailRouter.Authentication;

/// <summary>The customer tenant and the app registration its callouts are addressed to, bound from <c>Entra:AuthenticationEvents</c>.</summary>
// Microsoft.Identity.Web binds the same section and ignores the key it has no property for.
internal sealed class AuthenticationEventsOptions
{
    /// <summary>Configuration section this binds from.</summary>
    internal const string SectionName = "Entra:AuthenticationEvents";

    /// <summary>Authority host with its trailing slash, such as <c>https://tenant.ciamlogin.com/</c>.</summary>
    public string? Instance { get; set; }

    /// <summary>The customer tenant's id, which every callout must name.</summary>
    public string? TenantId { get; set; }

    /// <summary>The entra-mail-router app registration's client id: a v2 token's audience.</summary>
    public string? ClientId { get; set; }

    /// <summary>The registration's App ID URI, <c>api://{host}/{clientId}</c>: a v1 token's audience.</summary>
    public string? AppIdUri { get; set; }
}
