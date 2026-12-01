using Azure.Messaging.ServiceBus;

namespace FinoboPlatform.Infrastructure.ServiceBus;

/// <summary>A queue whose dead letters <see cref="DeadLetterPurge"/> deletes.</summary>
/// <param name="Client">The client of the namespace the queue is in.</param>
public sealed record PurgeTarget(ServiceBusClient Client, string QueueName);
