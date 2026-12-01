using System.Net.Mime;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.Core;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Meetings;

/// <summary>Queues each invitation on Service Bus within the send timeout; one that misses it is reported and lost.</summary>
internal sealed partial class ServiceBusMeetingInvitations(
    [FromKeyedServices(MeetingInvitationsOptions.ServiceBusKey)] ServiceBusSender sender,
    IIssueReporter issues,
    TimeProvider clock,
    ILogger<ServiceBusMeetingInvitations> logger) : IMeetingInvitations
{
    /// <summary>The issue raised for each invitation the queue did not confirm.</summary>
    internal const string NotQueuedIssue = "A meeting invitation may not have been queued";

    /// <summary>Sends the invitation as one message under its booking's id; never throws.</summary>
    public async Task InviteAsync(CustomerInvitation invitation)
    {
        ArgumentNullException.ThrowIfNull(invitation);

        // The booking's id, so duplicate detection drops a resend of the same invitation.
        var message = new ServiceBusMessage(BinaryData.FromObjectAsJson(invitation, JsonSerializerOptions.Web))
        {
            MessageId = invitation.BookingId.ToString(),
            ContentType = MediaTypeNames.Application.Json,
        };
        // The send runs in the request's completion callback, which a graceful shutdown waits for, so a queue that does not
        // answer in this long is given up on.
        using var sendTimeout = new CancellationTokenSource(Timeouts.MeetingInvitationSend, clock);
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

            // Deliberately wide: the meeting is booked whatever the queue did, and there is no outbox.
            ReportNotQueued(FailureReason.Of(failure), invitation.BookingId);
        }
    }

    private void ReportNotQueued(string reason, Guid bookingId)
    {
        LogNotQueued(reason, bookingId);
        issues.CaptureError(
            NotQueuedIssue,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["reason"] = reason,
                ["bookingId"] = bookingId,
            });
    }

    // "May": a send that times out can still have landed. The body carries the customer's email, so it is never logged.
    [LoggerMessage(
        EventId = 94,
        Level = LogLevel.Warning,
        Message = "A meeting invitation may not have been queued {Reason} {BookingId}")]
    private partial void LogNotQueued(string reason, Guid bookingId);
}
