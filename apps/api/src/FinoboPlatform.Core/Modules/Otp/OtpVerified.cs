namespace FinoboPlatform.Core.Modules.Otp;

/// <summary>What <c>POST /otp/verify</c> produced.</summary>
/// <param name="PhoneVerifiedToken">The signed proof of the number, read by <c>PhoneVerifiedProofRequirementHandler</c>.</param>
/// <param name="ExpiresInSeconds">How long that proof is accepted.</param>
/// <param name="Phone">The number the code proved, from the challenge.</param>
public sealed record OtpVerified(string PhoneVerifiedToken, int ExpiresInSeconds, string Phone);
