using FinoboPlatform.Core.Auth.Proofs;

namespace FinoboPlatform.Core.Auth.Interfaces;

/// <summary>
/// A request's identity: the caller has a verified phone and no account.
/// </summary>
public interface IPhoneVerifiedProofContext
{
    /// <summary>The proof this request presented.</summary>
    /// <exception cref="Errors.ForbiddenException">No guard established one.</exception>
    PhoneVerifiedProof Proof { get; }
}
