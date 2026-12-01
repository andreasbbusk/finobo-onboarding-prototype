using Azure.Messaging.ServiceBus;
using FinoboPlatform.Infrastructure.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Meetings;

/// <summary>Receives the invitation queue inside the API's process, so each customer is put on their meeting's event. See <c>docs/api/modules/meetings.md</c>.</summary>
internal sealed partial class MeetingInvitationProcessor(
    ServiceBusProcessor processor,
    MeetingInvitationSettlement settlement,
    IServiceScopeFactory scopes,
    ILogger<MeetingInvitationProcessor> logger) : IHostedService
{
    /// <summary>The issue raised for a processor error a person must clear.</summary>
    internal const string FailedIssue = "Meeting invitation processor failed";

    /// <summary>Starts receiving.</summary>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        processor.ProcessMessageAsync += settlement.SettleAsync;
        processor.ProcessErrorAsync += ReportErrorAsync;

        return processor.StartProcessingAsync(cancellationToken);
    }

    /// <summary>Stops receiving; an invitation in flight is left unsettled and delivered again.</summary>
    public Task StopAsync(CancellationToken cancellationToken) => processor.StopProcessingAsync(cancellationToken);

    /// <summary>The processor's settings, renewing a message's lock past every backoff it can wait out.</summary>
    internal static ServiceBusProcessorOptions Options(int maxDeliveryCount) => new()
    {
        // The settlement completes, abandons or dead-letters each message itself.
        AutoCompleteMessages = false,

        // A backoff holds its call for up to its wait, so the other invitations go on in the rest.
        MaxConcurrentCalls = 16,
        MaxAutoLockRenewalDuration = Redelivery.LockRenewal(maxDeliveryCount),
    };

    /// <summary>Logs a processor error, and raises an issue for one a person must clear.</summary>
    // The source and the reason only: the exception's message can carry the namespace and the queue.
    internal Task ReportErrorAsync(ProcessErrorEventArgs args)
    {
        LogProcessorError(args.ErrorSource, FailureReason.Of(args.Exception));
        ProcessorErrors.RaiseIfNeedsAPerson(args, FailedIssue, scopes);

        return Task.CompletedTask;
    }

    [LoggerMessage(EventId = 99, Level = LogLevel.Warning, Message = "Meeting invitation processor error {Source} {Reason}")]
    private partial void LogProcessorError(ServiceBusErrorSource source, string reason);
}
