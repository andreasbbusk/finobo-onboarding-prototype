namespace FinoboPlatform.Core.Modules.Otp;

/// <summary>The text the OTP module's failures reach the client with, and the one message it sends.</summary>
internal static class OtpMessages
{
    /// <summary>
    /// 400 from <c>POST /otp/verify</c>. One message for missing, unsigned, expired and wrong
    /// alike, because telling them apart would enumerate which numbers have a code outstanding.
    /// </summary>
    internal const string InvalidCode = "Invalid or expired verification code";

    /// <summary>429 from <c>POST /otp/send</c>: the per-number send quota.</summary>
    internal const string TooManySends =
        "Too many verification codes requested. Please wait before trying again.";

    /// <summary>429 from <c>POST /otp/send</c>: the per-number daily send cap.</summary>
    internal const string TooManySendsPerDay =
        "Too many verification codes requested in the last 24 hours. Please try again later.";

    /// <summary>429 from <c>POST /otp/verify</c>: the per-number attempt lock.</summary>
    internal const string TooManyAttempts = "Too many incorrect attempts. Please request a new code.";

    /// <summary>429 from <c>POST /otp/verify</c> and <c>POST /otp/send</c>: the per-number daily attempt cap, which a new code does not lift.</summary>
    internal const string TooManyAttemptsPerDay =
        "Too many incorrect attempts in the last 24 hours. Please try again later.";

    /// <summary>500 from <c>POST /otp/send</c>: the provider did not take the message.</summary>
    internal const string SendFailed = "Failed to send verification code";

    /// <summary>The SMS body, in Danish, with the code and the validity in whole minutes.</summary>
    internal static string CodeMessage(string code, int validForMinutes) =>
        $"Din Finobo kode er {code}. Den udløber om {validForMinutes} minutter.";
}
