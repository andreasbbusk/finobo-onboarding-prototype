using Azure.Messaging.ServiceBus;
using FinoboPlatform.Core;
using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.HubSpotUpload.Writes;
using FinoboPlatform.Infrastructure.ServiceBus;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.HubSpotUpload.ServiceBus;

/// <summary>Queues each write on Service Bus within the send timeout; a write that misses it is reported and lost.</summary>
internal sealed partial class ServiceBusHubSpotUpload(
    ServiceBusSender sender,
    IIssueReporter issues,
    TimeProvider clock,
    ILogger<ServiceBusHubSpotUpload> logger) : IHubSpotUpload
{
    private const string NotQueuedIssue = "HubSpot upload may not have queued a contact write";

    /// <summary>Sends the lead as one message; never throws.</summary>
    public Task SubmitLeadAsync(LeadSubmission lead) => QueueAsync(LeadWrite.From(lead, clock.GetUtcNow()));

    /// <summary>Sends the number as one message; never throws.</summary>
    public Task RecordVerifiedPhoneAsync(string email, string phone) => QueueAsync(VerifiedPhoneWrite.From(email, phone));

    /// <summary>Sends the answer as one message; never throws.</summary>
    public Task RecordEconomicCheckAsync(string email, bool accepted) => QueueAsync(EconomicCheckWrite.From(email, accepted));

    /// <summary>Sends the calculation as one message; never throws.</summary>
    public Task RecordCalculationAsync(CalculationSubmission calculation) => QueueAsync(CalculationWrite.From(calculation));

    /// <summary>Sends the booking as one message; never throws.</summary>
    public Task RecordSelfBookingAsync(string email, MeetingBooking booking, Guid bookingId) =>
        QueueAsync(SelfBookingWrite.From(email, booking, clock.GetUtcNow()), bookingId);

    private async Task QueueAsync(ContactWrite write, Guid? bookingId = null)
    {
        var message = ContactWriteMessage.From(write);
        // A send holds up the caller's request, or after a booking's answer the connection's next request and a graceful
        // shutdown, so a queue that does not answer in this long is given up on.
        using var sendTimeout = new CancellationTokenSource(Timeouts.HubSpotUploadSend, clock);
        Task? send = null;

        try
        {
            // The SDK ignores the token while it opens its connection, so the wait is bounded here as well.
            send = sender.SendMessageAsync(message, sendTimeout.Token);
            await send.WaitAsync(sendTimeout.Token);
        }
        catch (Exception failure)
        {
            // Observed, so a send abandoned here that fails later never reaches Sentry with the SDK's text.
            _ = send?.ContinueWith(abandonedSend => abandonedSend.Exception, TaskContinuationOptions.OnlyOnFaulted);

            // Deliberately wide: the user's flow continues whatever the queue did, and there is no outbox.
            ReportNotQueued(FailureReason.Of(failure), message.MessageId, bookingId);
        }
    }

    private void ReportNotQueued(string reason, string messageId, Guid? bookingId)
    {
        LogNotQueued(logger, reason, messageId);
        var context = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["reason"] = reason,
            ["messageId"] = messageId,
        };

        // The message id is random, so only the booking's id finds the meeting whose write was lost.
        if (bookingId is { } id)
        {
            context["bookingId"] = id;
        }

        issues.CaptureError(NotQueuedIssue, context);
    }

    // "May": a send that times out can still have landed.
    [LoggerMessage(
        EventId = 75,
        Level = LogLevel.Warning,
        Message = "HubSpot upload may not have queued a contact write {Reason} {MessageId}")]
    private static partial void LogNotQueued(ILogger logger, string reason, string messageId);
}
