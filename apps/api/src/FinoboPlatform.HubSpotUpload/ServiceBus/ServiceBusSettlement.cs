using System.Globalization;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.HubSpotUpload.HubSpot;
using FinoboPlatform.Infrastructure.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.HubSpotUpload.ServiceBus;

/// <summary>Writes one received message's contact to HubSpot and settles the message by the outcome.</summary>
internal sealed partial class ServiceBusSettlement(
    IServiceScopeFactory scopes,
    HubSpotUploadOptions options,
    TimeProvider clock,
    ILogger<ServiceBusSettlement> logger)
{
    /// <summary>The issue raised for each dead-lettered write.</summary>
    internal const string GaveUpIssue = "HubSpot upload gave up on a write";

    /// <summary>Completes a delivered write, backs off then abandons a transient failure, and dead-letters the rest.</summary>
    internal async Task SettleAsync(ProcessSessionMessageEventArgs args)
    {
        // The args token is cancelled by a stop only; a lost session lock is raised as an event instead.
        using var held = CancellationTokenSource.CreateLinkedTokenSource(args.CancellationToken);
        args.SessionLockLostAsync += _ => held.CancelAsync();

        try
        {
            await SettleUnderLockAsync(args, held.Token);
        }
        catch (OperationCanceledException) when (held.IsCancellationRequested)
        {
            // The lock was lost or the processor is stopping; the unsettled message comes back, so nothing is raised.
            LogInterrupted(logger, args.Message.MessageId, args.Message.DeliveryCount);
        }
    }

    private async Task SettleUnderLockAsync(ProcessSessionMessageEventArgs args, CancellationToken held)
    {
        // A scope per message, so the typed HubSpot client is never held past its handler's rotation.
        await using var scope = scopes.CreateAsyncScope();
        var message = args.Message;
        var outcome = ContactWriteMessage.Read(message.Body) is { } write
            ? await scope.ServiceProvider.GetRequiredService<ContactWriteHandler>().HandleAsync(write, held)
            : UploadOutcome.Unreadable;

        if (outcome.Ruling == UploadOutcome.Verdict.Delivered)
        {
            LogDelivered(logger, outcome.Operation, message.MessageId, message.DeliveryCount);

            // Not the processor's token: a stop after HubSpot accepted the write must not redeliver a lead that landed.
            await args.CompleteMessageAsync(message, CancellationToken.None);
        }
        else if (outcome.Ruling == UploadOutcome.Verdict.Transient && message.DeliveryCount < options.MaxDeliveryCount)
        {
            await BackOffAsync(args, outcome, held);
        }
        else
        {
            await GiveUpAsync(args, outcome, scope.ServiceProvider.GetRequiredService<IIssueReporter>(), held);
        }
    }

    // Waited out under the lock rather than rescheduled, which would let the contact's later writes overtake it.
    private async Task BackOffAsync(ProcessSessionMessageEventArgs args, UploadOutcome outcome, CancellationToken held)
    {
        var message = args.Message;
        var delay = Redelivery.Backoff(message.DeliveryCount);

        LogRetrying(logger, outcome.Operation, outcome.Status, outcome.Category, message.MessageId, message.DeliveryCount, delay);
        await Task.Delay(delay, clock, held);
        await args.AbandonMessageAsync(message, cancellationToken: held);
    }

    // Raised only once the dead letter landed; a lock lost first leaves the message to a later delivery or, after the
    // last one, to the broker's own dead letter and its alert.
    private async Task GiveUpAsync(
        ProcessSessionMessageEventArgs args,
        UploadOutcome outcome,
        IIssueReporter issues,
        CancellationToken held)
    {
        var message = args.Message;
        var reason = outcome.Ruling == UploadOutcome.Verdict.Rejected ? Redelivery.RejectedReason : Redelivery.RetriesExhaustedReason;
        var description = string.Create(
            CultureInfo.InvariantCulture,
            $"operation={outcome.Operation} status={outcome.Status} category={outcome.Category}");

        await args.DeadLetterMessageAsync(message, reason, description, held);
        LogGaveUp(logger, reason, outcome.Operation, outcome.Status, outcome.Category, message.MessageId, message.DeliveryCount);
        issues.CaptureError(
            GaveUpIssue,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["reason"] = reason,
                ["operation"] = outcome.Operation,
                ["status"] = outcome.Status,
                ["category"] = outcome.Category,
                ["messageId"] = message.MessageId,
                ["deliveryCount"] = message.DeliveryCount,
            });
    }

    // Operation, status, category, message id and delivery count only: the body and the session id carry the contact.
    [LoggerMessage(
        EventId = 72,
        Level = LogLevel.Information,
        Message = "HubSpot upload delivered a write {Operation} {MessageId} {DeliveryCount}")]
    private static partial void LogDelivered(ILogger logger, string operation, string messageId, int deliveryCount);

    [LoggerMessage(
        EventId = 73,
        Level = LogLevel.Warning,
        Message = "HubSpot upload will retry a write {Operation} {Status} {Category} {MessageId} {DeliveryCount} after {Delay}")]
    private static partial void LogRetrying(
        ILogger logger,
        string operation,
        int? status,
        string? category,
        string messageId,
        int deliveryCount,
        TimeSpan delay);

    [LoggerMessage(
        EventId = 74,
        Level = LogLevel.Error,
        Message = "HubSpot upload gave up on a write {Reason} {Operation} {Status} {Category} {MessageId} {DeliveryCount}")]
    private static partial void LogGaveUp(
        ILogger logger,
        string reason,
        string operation,
        int? status,
        string? category,
        string messageId,
        int deliveryCount);

    [LoggerMessage(
        EventId = 77,
        Level = LogLevel.Information,
        Message = "HubSpot upload was interrupted on a write {MessageId} {DeliveryCount}")]
    private static partial void LogInterrupted(ILogger logger, string messageId, int deliveryCount);
}
