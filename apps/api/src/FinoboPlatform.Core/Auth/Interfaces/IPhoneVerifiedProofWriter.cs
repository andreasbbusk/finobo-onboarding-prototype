using FinoboPlatform.Core.Auth.Proofs;

namespace FinoboPlatform.Core.Auth.Interfaces;

/// <summary>
/// Mints the phone-verified proof a caller presents after a successful OTP. Separate from
/// <see cref="IPhoneVerifiedProofReader"/> because only the OTP module mints one.
/// </summary>
public interface IPhoneVerifiedProofWriter
{
    /// <summary>The token that carries <paramref name="proof"/>.</summary>
    string Write(PhoneVerifiedProof proof);
}
