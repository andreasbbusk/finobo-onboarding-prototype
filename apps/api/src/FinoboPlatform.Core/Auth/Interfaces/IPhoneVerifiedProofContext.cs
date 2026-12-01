using FinoboPlatform.Core.Auth.Proofs;

namespace FinoboPlatform.Core.Auth.Interfaces;

/// <summary>
/// The pre-account half of a request's identity. Separate from <see cref="IAuthContext"/>
/// because a pre-account caller has a verified phone and no account at all.
/// </summary>
public interface IPhoneVerifiedProofContext
{
    /// <summary>The proof this request presented.</summary>
    /// <exception cref="Errors.ForbiddenException">No guard established one.</exception>
    PhoneVerifiedProof Proof { get; }
}
