using FinoboPlatform.Api.Modules.Otp.Requests;

namespace FinoboPlatform.Api.HubSpot;

/// <summary>Lets an endpoint's HubSpot write through only under marketing consent.</summary>
internal static partial class MarketingConsentGate
{
    // Any write can create the contact, so none reaches HubSpot without marketing consent.
    /// <summary>Runs <paramref name="write"/> when <paramref name="consents"/> grant marketing consent, and logs the skip otherwise.</summary>
    internal static Task WriteAsync(IReadOnlyList<ContactConsentInput> consents, ILoggerFactory loggerFactory, Func<Task> write)
    {
        if (ContactConsentInput.HasMarketingConsent(consents))
        {
            return write();
        }

        var logger = loggerFactory.CreateLogger(typeof(MarketingConsentGate));
        LogWriteSkipped(logger);

        return Task.CompletedTask;
    }

    [LoggerMessage(
        EventId = 32,
        Level = LogLevel.Information,
        Message = "HubSpot write skipped without marketing consent")]
    private static partial void LogWriteSkipped(ILogger logger);
}
