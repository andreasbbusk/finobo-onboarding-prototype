using FinoboPlatform.Core.Auth.Proofs;

namespace FinoboPlatform.Core.Auth.Interfaces;

/// <summary>
/// Turns a phone-verified cookie value into the proof it carries. Expiry is deliberately
/// not this port's job — <c>docs/api/shared/proof-chain.md</c>.
/// </summary>
public interface IPhoneVerifiedProofReader
{
    /// <summary>Reads the proof a token carries.</summary>
    /// <returns>The proof, or <see langword="null"/> when the signature, purpose or shape does not hold.</returns>
    PhoneVerifiedProof? Read(string token);
}
