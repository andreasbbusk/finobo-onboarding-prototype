namespace FinoboPlatform.Api.Modules.Otp;

/// <summary>
/// The paths, the tag and the operation ids this module publishes. An operation id names
/// the client's route constant: <c>sendOtp</c> becomes <c>SEND_OTP_ROUTE</c>.
/// </summary>
internal static class OtpRoutes
{
    /// <summary>The module's route prefix.</summary>
    internal const string Otp = "/otp";

    /// <summary>A verification code, sent by SMS.</summary>
    internal const string Send = "/send";

    /// <summary>The code, exchanged for a phone-verified proof.</summary>
    internal const string Verify = "/verify";

    /// <summary>The OpenAPI tag every route here carries.</summary>
    internal const string Tag = "otp";

    /// <summary>Operation id for <c>POST /otp/send</c>.</summary>
    internal const string SendOperation = "sendOtp";

    /// <summary>Operation id for <c>POST /otp/verify</c>.</summary>
    internal const string VerifyOperation = "verifyOtp";
}
