using FinoboPlatform.Core.Auth.Callers;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.Core.Auth.Proofs;

/// <summary>
/// The request-scoped <see cref="IPhoneVerifiedProofContext"/>, filled in by the proof
/// guard. Held to the same null-object rule as <see cref="AuthContext"/>.
/// </summary>
public sealed class PhoneVerifiedProofContext : IPhoneVerifiedProofContext
{
    private PhoneVerifiedProof? _proof;

    /// <inheritdoc/>
    public PhoneVerifiedProof Proof =>
        _proof ?? throw new ForbiddenException(AuthMessages.PhoneVerificationRequired);

    /// <summary>Records the proof the guard just verified.</summary>
    /// <exception cref="InvalidOperationException">A proof was already established.</exception>
    public void Establish(PhoneVerifiedProof proof)
    {
        ArgumentNullException.ThrowIfNull(proof);

        if (_proof is not null)
        {
            throw new InvalidOperationException("The request already has an established proof.");
        }

        _proof = proof;
    }
}
