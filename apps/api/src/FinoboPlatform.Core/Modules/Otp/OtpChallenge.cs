namespace FinoboPlatform.Core.Modules.Otp;

/// <summary>
/// The pre-account OTP challenge, and the whole of the pre-account OTP state: it lives in a
/// cookie on the caller's browser and in no server-side row.
/// </summary>
/// <param name="Phone">The number the code was sent to, canonical E.164.</param>
/// <param name="CodeHash">The code's keyed digest, from <see cref="Interfaces.IOtpChallengeCodec.Digest"/>. The code itself is never stored.</param>
/// <param name="ExpiresAt">When it stops being accepted; a moment, not the payload's Unix <c>exp</c>.</param>
public sealed record OtpChallenge(string Phone, string CodeHash, DateTimeOffset ExpiresAt);
