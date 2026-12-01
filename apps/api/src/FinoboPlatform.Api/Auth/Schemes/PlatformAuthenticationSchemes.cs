namespace FinoboPlatform.Api.Auth.Schemes;

/// <summary>Authentication scheme names.</summary>
// No default scheme, so an unguarded route stays anonymous even when it carries a token.
internal static class PlatformAuthenticationSchemes
{
    /// <summary>Customer tokens from the external tenant, bound from <c>Entra:Customers</c>.</summary>
    internal const string Customers = "Customers";

    /// <summary>Staff tokens from the workforce tenant, bound from <c>Entra:Staff</c>.</summary>
    internal const string Staff = "Staff";

    /// <summary>A machine caller's service token.</summary>
    internal const string ServiceToken = "ServiceToken";
}
