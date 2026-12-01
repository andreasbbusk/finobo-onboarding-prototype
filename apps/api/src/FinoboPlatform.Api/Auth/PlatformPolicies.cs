namespace FinoboPlatform.Api.Auth;

/// <summary>Authorization policy names. See <c>docs/api/shared/auth-guards.md</c>.</summary>
internal static class PlatformPolicies
{
    /// <summary>A customer token the tenant's metadata validates.</summary>
    internal const string Authenticated = "Authenticated";

    /// <summary>A signed, unexpired phone-verified cookie, which is not a session.</summary>
    internal const string PhoneVerifiedProof = "PhoneVerifiedProof";

    /// <summary>An active service token for the purpose the endpoint declared.</summary>
    internal const string ServiceToken = "ServiceToken";
}
