using FinoboPlatform.Core.Modules.Otp.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>
/// Counts through the real store but reads every count as zero, as a request racing others sees it,
/// so only the checks after a charge can refuse.
/// </summary>
internal sealed class StaleReadOtpAttemptStore(IOtpAttemptStore store) : IOtpAttemptStore
{
    /// <inheritdoc/>
    public (int Count, DateTimeOffset WindowEnd) CountSend(string phone, TimeSpan window) => store.CountSend(phone, window);

    /// <summary>Zero, whatever the store holds.</summary>
    public int Sends(string phone, TimeSpan window) => 0;

    /// <inheritdoc/>
    public void RefundSend(string phone, TimeSpan window, DateTimeOffset windowEnd) =>
        store.RefundSend(phone, window, windowEnd);

    /// <inheritdoc/>
    public int CountVerifyAttempt(string phone, TimeSpan window) => store.CountVerifyAttempt(phone, window);

    /// <summary>Zero, whatever the store holds.</summary>
    public int VerifyAttempts(string phone, TimeSpan window) => 0;

    /// <inheritdoc/>
    public void ClearVerifyAttempts(string phone, TimeSpan window) => store.ClearVerifyAttempts(phone, window);
}
