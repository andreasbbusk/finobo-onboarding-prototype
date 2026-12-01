using Azure.Identity;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.Infrastructure.ServiceBus;

/// <summary>Which of a processor's errors a person must clear, and the issue each of those raises.</summary>
public static class ProcessorErrors
{
    /// <summary>Raises the issue <paramref name="issueMessage"/> with the error's source and reason where a person must clear the error.</summary>
    public static void RaiseIfNeedsAPerson(ProcessErrorEventArgs args, string issueMessage, IServiceScopeFactory scopes)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(scopes);

        if (!NeedsAPerson(args))
        {
            return;
        }

        // A scope per error, as the issue reporter is scoped and the processor is not.
        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<IIssueReporter>().CaptureError(
            issueMessage,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["source"] = args.ErrorSource.ToString(),
                ["reason"] = FailureReason.Of(args.Exception),
            });
    }

    // A missing identity or role, a missing or disabled queue, or a bug in the handler; nothing is received until fixed.
    private static bool NeedsAPerson(ProcessErrorEventArgs args) =>
        args.Exception is UnauthorizedAccessException or AuthenticationFailedException
        || (args.Exception as ServiceBusException)?.Reason
            is ServiceBusFailureReason.MessagingEntityNotFound or ServiceBusFailureReason.MessagingEntityDisabled
        || (args.ErrorSource == ServiceBusErrorSource.ProcessMessageCallback && args.Exception is not ServiceBusException);
}
