namespace FinoboPlatform.Core.Auth.Proofs;

// No `purpose` member: stopping a challenge token's replay is the signature check's job, not a
// reader's. See docs/api/shared/proof-chain.md.
/// <summary>A pre-account caller's proof that they hold the phone they are onboarding with.</summary>
/// <param name="Phone">The number the proof was issued for.</param>
/// <param name="ExpiresAt">When the proof stops being accepted — a moment, not the wire's Unix <c>exp</c>.</param>
public sealed record PhoneVerifiedProof(string Phone, DateTimeOffset ExpiresAt);
