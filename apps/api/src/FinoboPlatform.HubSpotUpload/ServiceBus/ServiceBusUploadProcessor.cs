using Azure.Messaging.ServiceBus;
using FinoboPlatform.Core;
using FinoboPlatform.Infrastructure.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.HubSpotUpload.ServiceBus;

/// <summary>Receives the upload queue one contact session at a time, inside the API's process.</summary>
internal sealed partial class ServiceBusUploadProcessor(
    ServiceBusSessionProcessor processor,
    ServiceBusSettlement settlement,
    IServiceScopeFactory scopes,
    ILogger<ServiceBusUploadProcessor> logger) : IHostedService
{
    /// <summary>The issue raised for a processor error a person must clear.</summary>
    internal const string FailedIssue = "HubSpot upload processor failed";

    /// <summary>Starts receiving.</summary>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        processor.ProcessMessageAsync += settlement.SettleAsync;
        processor.ProcessErrorAsync += ReportErrorAsync;

        return processor.StartProcessingAsync(cancellationToken);
    }

    /// <summary>Stops receiving; a write in flight is left unsettled and delivered again.</summary>
    public Task StopAsync(CancellationToken cancellationToken) => processor.StopProcessingAsync(cancellationToken);

    /// <summary>The session processor's settings, renewing a session's lock past every backoff of a write.</summary>
    internal static ServiceBusSessionProcessorOptions Options(int maxDeliveryCount) => new()
    {
        // The settlement completes, abandons or dead-letters each message itself.
        AutoCompleteMessages = false,

        // One message at a time per contact keeps its writes in order.
        MaxConcurrentCallsPerSession = 1,
        MaxConcurrentSessions = 16,

        // An idle session frees its slot for another contact sooner than the one-minute default.
        SessionIdleTimeout = Timeouts.HubSpotUploadSessionIdle,
        MaxAutoLockRenewalDuration = Redelivery.LockRenewal(maxDeliveryCount),
    };

    /// <summary>Logs a processor error, and raises an issue for one a person must clear.</summary>
    // The source and the reason only: the exception's message can carry the session id.
    internal Task ReportErrorAsync(ProcessErrorEventArgs args)
    {
        LogProcessorError(logger, args.ErrorSource, FailureReason.Of(args.Exception));
        ProcessorErrors.RaiseIfNeedsAPerson(args, FailedIssue, scopes);

        return Task.CompletedTask;
    }

    [LoggerMessage(
        EventId = 76,
        Level = LogLevel.Warning,
        Message = "HubSpot upload processor error {Source} {Reason}")]
    private static partial void LogProcessorError(ILogger logger, ServiceBusErrorSource source, string reason);
}
