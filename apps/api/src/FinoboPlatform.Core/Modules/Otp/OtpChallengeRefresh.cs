namespace FinoboPlatform.Core.Modules.Otp;

/// <summary>The <c>details</c> payload on the 400 a wrong code answers with.</summary>
/// <param name="ChallengeToken">The same challenge, re-signed, so the caller may try again.</param>
public sealed record OtpChallengeRefresh(string ChallengeToken);
