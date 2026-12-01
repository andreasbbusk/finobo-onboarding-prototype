using FinoboPlatform.ContractTests.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.Proofs;
using FinoboPlatform.Core.Modules.Otp;
using FinoboPlatform.Core.Modules.Otp.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// Stands in for <see cref="OnboardingProofCodec"/>, unsigned because the OTP endpoints need only a
/// round trip; <see cref="OnboardingProofVectorTests"/> pins the signing. A string it did not mint
/// reads as null, so the unreadable-challenge path is reachable.
/// </summary>
internal sealed class ScriptedOtpProofCodec : IOtpChallengeCodec, IPhoneVerifiedProofWriter
{
    private const string ChallengePrefix = "challenge";

    private const string ProofPrefix = "proof";

    private const char Separator = '|';

    private static readonly OnboardingProofCodec RealCodec = new("scripted-proof-secret");

    /// <summary>A challenge token for a code the test chose, as the endpoint would mint one.</summary>
    internal static string ChallengeFor(string phone, string code, DateTimeOffset expiresAt) =>
        Token(ChallengePrefix, phone, RealCodec.Digest(phone, expiresAt, code), expiresAt);

    /// <summary>The production digest under a test secret, so a challenge carries what production mints.</summary>
    public string Digest(string phone, DateTimeOffset expiresAt, string code) =>
        RealCodec.Digest(phone, expiresAt, code);

    public string Write(OtpChallenge challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);

        return Token(ChallengePrefix, challenge.Phone, challenge.CodeHash, challenge.ExpiresAt);
    }

    public string Write(PhoneVerifiedProof proof)
    {
        ArgumentNullException.ThrowIfNull(proof);

        return string.Join(Separator, ProofPrefix, proof.Phone, proof.ExpiresAt.ToUnixTimeSeconds());
    }

    public OtpChallenge? Read(string token)
    {
        var parts = token?.Split(Separator) ?? [];

        return parts is [ChallengePrefix, var phone, var codeHash, var expiry]
            && long.TryParse(expiry, out var unixSeconds)
                ? new OtpChallenge(phone, codeHash, DateTimeOffset.FromUnixTimeSeconds(unixSeconds))
                : null;
    }

    private static string Token(string prefix, string phone, string codeHash, DateTimeOffset expiresAt) =>
        string.Join(Separator, prefix, phone, codeHash, expiresAt.ToUnixTimeSeconds());
}
