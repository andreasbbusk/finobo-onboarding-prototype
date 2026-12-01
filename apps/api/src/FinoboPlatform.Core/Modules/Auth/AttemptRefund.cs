using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>Gives back an attempt charged for a presentation that failed through no wrong code of the customer's.</summary>
internal static partial class AttemptRefund
{
    /// <summary>Runs <paramref name="refund"/> on no cancellation, logging rather than throwing if it fails.</summary>
    // Swallowed so the failure that caused the refund stays the one reported; a lost refund
    // leaves one attempt charged, which fails closed.
    internal static async Task RefundAsync(Func<CancellationToken, Task> refund, ILogger logger)
    {
        try
        {
            await refund(CancellationToken.None);
        }
        catch (Exception failure)
        {
            LogRefundFailed(logger, failure);
        }
    }

    [LoggerMessage(
        EventId = 56,
        Level = LogLevel.Warning,
        Message = "A charged auth flow attempt could not be refunded")]
    private static partial void LogRefundFailed(ILogger logger, Exception failure);
}
