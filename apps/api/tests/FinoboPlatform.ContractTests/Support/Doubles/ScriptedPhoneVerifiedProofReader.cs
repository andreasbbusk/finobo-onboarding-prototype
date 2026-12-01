using FinoboPlatform.ContractTests.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.Proofs;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// Stands in for <see cref="OnboardingProofCodec"/> on the reading side, so these tests stay about
/// the guard; <see cref="OnboardingProofVectorTests"/> pins the signing.
/// </summary>
internal sealed class ScriptedPhoneVerifiedProofReader(PhoneVerifiedProof? proof) : IPhoneVerifiedProofReader
{
    /// <summary>The cookie value this reader treats as genuinely signed.</summary>
    internal const string SignedToken = "signed-proof";

    private const string SignedForPrefix = SignedToken + "/";

    /// <summary>A cookie value this reader treats as signed for <paramref name="phone"/>, with the scripted expiry.</summary>
    internal static string SignedTokenFor(string phone) => SignedForPrefix + phone;

    public PhoneVerifiedProof? Read(string token) => token switch
    {
        SignedToken => proof,
        _ when token.StartsWith(SignedForPrefix, StringComparison.Ordinal) =>
            proof is null ? null : proof with { Phone = token[SignedForPrefix.Length..] },
        _ => null,
    };
}
