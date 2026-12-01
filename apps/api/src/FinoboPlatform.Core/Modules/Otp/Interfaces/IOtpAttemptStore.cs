namespace FinoboPlatform.Core.Modules.Otp.Interfaces;

/// <summary>
/// The per-number counters behind the <see cref="OtpPolicy"/> quotas, one per window length, apart
/// from the per-IP limits on the same routes. Per process, so the quota holds only because the API
/// runs one replica.
/// </summary>
public interface IOtpAttemptStore
{
    /// <summary>Counts one code request and answers with the running total and the end of the window it went into.</summary>
    (int Count, DateTimeOffset WindowEnd) CountSend(string phone, TimeSpan window);

    /// <summary>Code requests recorded for <paramref name="phone"/> in the window, or zero.</summary>
    int Sends(string phone, TimeSpan window);

    /// <summary>Gives back one code request counted in the window ending at <paramref name="windowEnd"/>, if that window is still the number's.</summary>
    void RefundSend(string phone, TimeSpan window, DateTimeOffset windowEnd);

    /// <summary>Counts one verify attempt and answers with the running total in the window.</summary>
    int CountVerifyAttempt(string phone, TimeSpan window);

    /// <summary>Verify attempts recorded for <paramref name="phone"/> in the window, or zero.</summary>
    int VerifyAttempts(string phone, TimeSpan window);

    /// <summary>Forgets the verify attempts for <paramref name="phone"/> in the window, on a correct code.</summary>
    void ClearVerifyAttempts(string phone, TimeSpan window);
}
