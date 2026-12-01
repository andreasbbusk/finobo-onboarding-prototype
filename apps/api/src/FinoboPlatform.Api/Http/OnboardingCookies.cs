namespace FinoboPlatform.Api.Http;

/// <summary>
/// Cookie names in the onboarding proof chain, a wire contract with <c>apps/web</c>, which sets
/// them. See <c>docs/api/shared/proof-chain.md</c>.
/// </summary>
public static class OnboardingCookies
{
    /// <summary>Carries the proof that a caller holds the phone they are onboarding with.</summary>
    public const string PhoneVerified = "finobo_phone_verified";

    /// <summary>
    /// Carries the outstanding OTP challenge: the number, the code's digest and its expiry.
    /// Read by <c>POST /otp/verify</c> as input, not by a guard as a credential.
    /// </summary>
    public const string OtpChallenge = "finobo_otp_challenge";
}
