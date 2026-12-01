namespace FinoboPlatform.Core.Modules.Otp;

/// <summary>
/// The numbers the pre-account OTP flow is governed by. Constants rather than configuration,
/// because changing one is a security decision and should be a reviewed code change.
/// </summary>
public static class OtpPolicy
{
    // The code lifetime and the counter window share one number with no recorded reason.
    /// <summary>How long a code stays valid, and the window the short counters age out over.</summary>
    public static TimeSpan Ttl { get; } = TimeSpan.FromMinutes(5);

    /// <summary>The window the daily counters age out over.</summary>
    public static TimeSpan DailyWindow { get; } = TimeSpan.FromHours(24);

    /// <summary>How long the phone-verified proof issued on success is accepted.</summary>
    public static TimeSpan PhoneVerifiedTtl { get; } = TimeSpan.FromHours(1);

    /// <summary>Codes a caller may request for one number inside <see cref="Ttl"/>.</summary>
    public static int MaxSendsPerWindow => 3;

    /// <summary>Codes one number may be sent inside <see cref="DailyWindow"/>.</summary>
    public static int MaxSendsPerDay => 4;

    /// <summary>Guesses a caller may make for one number inside <see cref="Ttl"/>; a correct one clears the count.</summary>
    public static int MaxVerifyAttempts => 5;

    /// <summary>Guesses one number may take inside <see cref="DailyWindow"/>; a correct one clears the count.</summary>
    public static int MaxVerifyAttemptsPerDay => 10;
}
