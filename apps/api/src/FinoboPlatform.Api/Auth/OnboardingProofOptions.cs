namespace FinoboPlatform.Api.Auth;

/// <summary>
/// The onboarding proof chain's signing secret. A mismatch with <c>apps/web</c> fails no startup:
/// every proof silently reads as forged. See <c>docs/api/shared/proof-chain.md</c>.
/// </summary>
public sealed class OnboardingProofOptions
{
    /// <summary>Configuration section this binds from.</summary>
    public const string SectionName = "OnboardingProof";

    /// <summary>
    /// Bound from <c>OnboardingProof:Secret</c> (<c>OnboardingProof__Secret</c>), not the web's
    /// <c>ONBOARDING_PROOF_SECRET</c>. When unset, Development and Test fall back to the trusted-proxy secret.
    /// </summary>
    public string? Secret { get; set; }
}
