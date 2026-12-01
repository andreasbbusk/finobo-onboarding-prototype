using Azure.Messaging.ServiceBus;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>A received message whose settlement is recorded instead of sent to a broker.</summary>
internal sealed class RecordingMessageArgs(ServiceBusReceivedMessage message, CancellationToken cancellationToken)
    : ProcessMessageEventArgs(message, receiver: null, cancellationToken)
{
    /// <summary>How the message was settled: <c>complete</c>, <c>abandon</c> or <c>dead-letter</c>; null until it is.</summary>
    internal string? Settlement { get; private set; }

    /// <summary>The dead-letter reason, where it was dead-lettered.</summary>
    internal string? DeadLetterReason { get; private set; }

    /// <summary>Where set, every settlement fails with this instead of being recorded.</summary>
    internal Exception? SettlementFailure { get; set; }

    /// <summary>Raises the lock-lost event as the processor does when a renewal fails or runs out.</summary>
    internal Task LoseMessageLockAsync() => OnMessageLockLostAsync(new MessageLockLostEventArgs(Message, null));

    /// <inheritdoc/>
    public override Task CompleteMessageAsync(ServiceBusReceivedMessage message, CancellationToken cancellationToken = default) =>
        Settle("complete");

    /// <inheritdoc/>
    public override Task AbandonMessageAsync(
        ServiceBusReceivedMessage message,
        IDictionary<string, object>? propertiesToModify = null,
        CancellationToken cancellationToken = default) =>
        Settle("abandon");

    /// <inheritdoc/>
    public override Task DeadLetterMessageAsync(
        ServiceBusReceivedMessage message,
        string deadLetterReason,
        string? deadLetterErrorDescription = null,
        CancellationToken cancellationToken = default)
    {
        DeadLetterReason = deadLetterReason;

        return Settle("dead-letter");
    }

    private Task Settle(string settlement)
    {
        if (SettlementFailure is not null)
        {
            return Task.FromException(SettlementFailure);
        }

        Settlement = Settlement is null
            ? settlement
            : throw new InvalidOperationException("The message was settled twice.");

        return Task.CompletedTask;
    }
}
