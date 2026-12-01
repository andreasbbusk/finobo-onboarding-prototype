using System.Globalization;
using System.Net;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Graph;
using Microsoft.Graph.Models;
using Microsoft.Graph.Models.ODataErrors;
using Microsoft.Kiota.Abstractions;

namespace FinoboPlatform.Infrastructure.Meetings;

/// <summary>Puts one received invitation's customer on their meeting's event and settles the message by Graph's answer.</summary>
/// <param name="maxDeliveryCount">The queue's own, the delivery the settlement dead-letters on.</param>
internal sealed partial class MeetingInvitationSettlement(
    GraphServiceClient graph,
    int maxDeliveryCount,
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<MeetingInvitationSettlement> logger)
{
    /// <summary>The issue raised for each dead-lettered invitation.</summary>
    internal const string GaveUpIssue = "A meeting invitation was dead-lettered";

    /// <summary>The dead-letter reason for a message that holds no invitation.</summary>
    internal const string UnreadableReason = "unreadable";

    /// <summary>The dead-letter reason for an invitation whose event the consultant deleted.</summary>
    internal const string EventNotFoundReason = "event-not-found";

    // Strict, so a body without one of the four fields is unreadable rather than a PATCH with nulls in it.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>Completes an invitation Graph took, backs off then abandons a transient failure, and dead-letters the rest.</summary>
    internal async Task SettleAsync(ProcessMessageEventArgs args)
    {
        // The args token is cancelled by a stop only; a lost message lock is raised as an event instead.
        using var stopOrLockLoss = CancellationTokenSource.CreateLinkedTokenSource(args.CancellationToken);
        args.MessageLockLostAsync += _ => stopOrLockLoss.CancelAsync();

        try
        {
            await SettleUnderLockAsync(args, stopOrLockLoss.Token);
        }
        catch (OperationCanceledException) when (stopOrLockLoss.IsCancellationRequested)
        {
            // The unsettled message comes back, so nothing is raised.
            LogInterrupted(args.Message.MessageId, args.Message.DeliveryCount);
        }
    }

    private async Task SettleUnderLockAsync(ProcessMessageEventArgs args, CancellationToken cancellationToken)
    {
        var message = args.Message;

        if (Read(message.Body) is not { } invitation)
        {
            await GiveUpAsync(args, UnreadableReason, failure: null, cancellationToken);
            return;
        }

        try
        {
            await AddAttendeeAsync(invitation, cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            await SettleFailureAsync(args, failure, cancellationToken);
            return;
        }

        // After the PATCH's catch, so a complete that fails once Graph took the invitation is neither retried nor dead-lettered.
        LogInvited(message.MessageId, message.DeliveryCount);
        await args.CompleteMessageAsync(message, cancellationToken);
    }

    // Only a 404 or a 400 comes right on no delivery; a token, a connection or Graph itself can on a later one.
    private Task SettleFailureAsync(ProcessMessageEventArgs args, Exception failure, CancellationToken cancellationToken) =>
        Status(failure) switch
        {
            // The consultant deleted the event, so no delivery can invite to it; the issue lets someone call the customer.
            (int)HttpStatusCode.NotFound => GiveUpAsync(args, EventNotFoundReason, failure, cancellationToken),
            (int)HttpStatusCode.BadRequest => GiveUpAsync(args, Redelivery.RejectedReason, failure, cancellationToken),
            _ when args.Message.DeliveryCount < maxDeliveryCount => BackOffAsync(args, failure, cancellationToken),
            _ => GiveUpAsync(args, Redelivery.RetriesExhaustedReason, failure, cancellationToken),
        };

    private static CustomerInvitation? Read(BinaryData body)
    {
        try
        {
            return body.ToObjectFromJson<CustomerInvitation>(Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Graph's status and code only, never its text, which can name the consultant or the customer.
    private static int? Status(Exception? failure) => (failure as ApiException)?.ResponseStatusCode;

    private static string? ErrorCode(Exception? failure) => (failure as ODataError)?.Error?.Code;

    // A PATCH that repeats sends no second mail, so a redelivery after a lost settle is harmless.
    private Task<Event?> AddAttendeeAsync(CustomerInvitation invitation, CancellationToken cancellationToken)
    {
        var attendee = new Attendee { EmailAddress = new EmailAddress { Address = invitation.Email }, Type = AttendeeType.Required };

        return GraphResends.AnsweredAsync(graph.Users[invitation.ConsultantId.ToString()].Events[invitation.CalendarEventId]
            .PatchAsync(new Event { Attendees = [attendee] }, cancellationToken: cancellationToken));
    }

    // Waited out under the lock, which the processor renews past every wait.
    private async Task BackOffAsync(ProcessMessageEventArgs args, Exception failure, CancellationToken cancellationToken)
    {
        var message = args.Message;
        var delay = Redelivery.Backoff(message.DeliveryCount);

        LogRetrying(message.MessageId, message.DeliveryCount, Status(failure), ErrorCode(failure), failure.GetType().Name, delay);
        await Task.Delay(delay, clock, cancellationToken);
        await args.AbandonMessageAsync(message, cancellationToken: cancellationToken);
    }

    // Raised only once the dead letter landed, where a person can send it again by hand.
    private async Task GiveUpAsync(ProcessMessageEventArgs args, string reason, Exception? failure, CancellationToken cancellationToken)
    {
        var message = args.Message;
        var (status, errorCode) = (Status(failure), ErrorCode(failure));

        await args.DeadLetterMessageAsync(
            message, reason, string.Create(CultureInfo.InvariantCulture, $"status={status} code={errorCode}"), cancellationToken);
        LogGaveUp(reason, message.MessageId, message.DeliveryCount, status, errorCode, failure?.GetType().Name);

        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<IIssueReporter>().CaptureError(
            GaveUpIssue,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["reason"] = reason,
                ["bookingId"] = message.MessageId,
                ["status"] = status,
                ["errorCode"] = errorCode,
            });
    }

    // The message id is the booking's id; the body carries the customer's email, so it is never logged.
    [LoggerMessage(EventId = 95, Level = LogLevel.Information, Message = "Invited the customer of booking {BookingId} {DeliveryCount}")]
    private partial void LogInvited(string bookingId, int deliveryCount);

    [LoggerMessage(
        EventId = 97,
        Level = LogLevel.Error,
        Message = "Dead-lettered the invitation of booking {BookingId} {Reason} {DeliveryCount} {Status} {ErrorCode} {FailureType}")]
    private partial void LogGaveUp(string reason, string bookingId, int deliveryCount, int? status, string? errorCode, string? failureType);

    [LoggerMessage(
        EventId = 98,
        Level = LogLevel.Warning,
        Message = "Retrying the invitation of booking {BookingId} after {Delay} {DeliveryCount} {Status} {ErrorCode} {FailureType}")]
    private partial void LogRetrying(string bookingId, int deliveryCount, int? status, string? errorCode, string failureType, TimeSpan delay);

    [LoggerMessage(EventId = 96, Level = LogLevel.Information, Message = "Interrupted the invitation of booking {BookingId} {DeliveryCount}")]
    private partial void LogInterrupted(string bookingId, int deliveryCount);
}
