namespace FinoboPlatform.Core.Modules.Otp.Interfaces;

/// <summary>
/// Turns an <see cref="OtpChallenge"/> into the opaque token the web stores, and back. It answers
/// whether a token is genuine; <see cref="OtpService"/> decides whether it is still live.
/// </summary>
public interface IOtpChallengeCodec
{
    /// <summary>The keyed digest of <paramref name="code"/>, bound to its challenge: the only form a challenge carries it in.</summary>
    string Digest(string phone, DateTimeOffset expiresAt, string code);

    /// <summary>The token that carries <paramref name="challenge"/>.</summary>
    string Write(OtpChallenge challenge);

    /// <summary>The challenge <paramref name="token"/> carries.</summary>
    /// <returns><see langword="null"/> where the signature, the purpose or the shape does not hold.</returns>
    OtpChallenge? Read(string token);
}
