using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.Proofs;
using FinoboPlatform.Core.Modules.Otp;
using FinoboPlatform.Core.Modules.Otp.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>
/// Stands in for <see cref="OnboardingProofCodec"/>, unsigned because <see cref="OtpService"/> needs
/// only a round trip; <c>OnboardingProofVectorTests</c> pins the signing. A token it did not mint
/// reads as null.
/// </summary>
internal sealed class ReversibleProofCodec : IOtpChallengeCodec, IPhoneVerifiedProofWriter
{
    private const string ChallengePrefix = "challenge";

    private const string ProofPrefix = "proof";

    private const char Separator = '|';

    private static readonly OnboardingProofCodec RealCodec = new("reversible-proof-secret");

    /// <summary>The production digest under a test secret, so a challenge carries what production mints.</summary>
    public string Digest(string phone, DateTimeOffset expiresAt, string code) =>
        RealCodec.Digest(phone, expiresAt, code);

    /// <summary>Writes the challenge as its own fields, separated and unsigned.</summary>
    public string Write(OtpChallenge challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);

        return string.Join(
            Separator,
            ChallengePrefix,
            challenge.Phone,
            challenge.CodeHash,
            challenge.ExpiresAt.ToUnixTimeSeconds());
    }

    /// <summary>Writes the proof as its own fields, separated and unsigned.</summary>
    public string Write(PhoneVerifiedProof proof)
    {
        ArgumentNullException.ThrowIfNull(proof);

        return string.Join(Separator, ProofPrefix, proof.Phone, proof.ExpiresAt.ToUnixTimeSeconds());
    }

    /// <summary>Reads back a challenge this codec wrote.</summary>
    /// <returns>The challenge, or <see langword="null"/> for anything it did not mint.</returns>
    public OtpChallenge? Read(string token)
    {
        var parts = token?.Split(Separator) ?? [];

        return parts is [ChallengePrefix, var phone, var codeHash, var expiry]
            && long.TryParse(expiry, out var unixSeconds)
                ? new OtpChallenge(phone, codeHash, DateTimeOffset.FromUnixTimeSeconds(unixSeconds))
                : null;
    }
}
