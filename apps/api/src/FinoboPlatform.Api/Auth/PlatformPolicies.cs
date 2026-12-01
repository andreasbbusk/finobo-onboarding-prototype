namespace FinoboPlatform.Api.Auth;

/// <summary>Authorization policy names. See <c>docs/api/shared/auth-guards.md</c>.</summary>
internal static class PlatformPolicies
{
    /// <summary>A signed, unexpired phone-verified cookie, which is not a session.</summary>
    internal const string PhoneVerifiedProof = "PhoneVerifiedProof";
}
