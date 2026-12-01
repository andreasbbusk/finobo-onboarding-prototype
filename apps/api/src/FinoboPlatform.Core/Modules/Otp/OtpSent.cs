namespace FinoboPlatform.Core.Modules.Otp;

/// <summary>What <c>POST /otp/send</c> produced.</summary>
/// <param name="ChallengeToken">The signed challenge, opaque to the caller and kept in an httpOnly cookie.</param>
/// <param name="ExpiresInSeconds">How long the code stays verifiable.</param>
public sealed record OtpSent(string ChallengeToken, int ExpiresInSeconds);
