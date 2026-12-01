using Azure.Messaging.ServiceBus;

namespace FinoboPlatform.Infrastructure.ServiceBus;

/// <summary>What a log line or an issue may say about a Service Bus failure.</summary>
public static class FailureReason
{
    /// <summary>The Service Bus failure reason, or else the exception's type name.</summary>
    // Never the message, which can carry the namespace, the session id and more.
    public static string Of(Exception failure) =>
        (failure as ServiceBusException)?.Reason.ToString() ?? failure.GetType().Name;
}
