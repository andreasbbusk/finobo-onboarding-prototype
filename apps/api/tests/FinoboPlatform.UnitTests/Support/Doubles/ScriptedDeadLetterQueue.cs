using Azure.Messaging.ServiceBus;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>A client whose receiver hands out the scripted dead letters in order and records how each was settled.</summary>
internal sealed class ScriptedDeadLetterQueue : ServiceBusClient
{
    private readonly Receiver _receiver;

    /// <summary>A dead-letter queue holding <paramref name="letters"/> in queue order.</summary>
    internal ScriptedDeadLetterQueue(params ServiceBusReceivedMessage[] letters) => _receiver = new Receiver(letters, this);

    /// <summary>A dead-letter queue every receive fails on with <paramref name="failure"/>.</summary>
    internal ScriptedDeadLetterQueue(Exception failure)
        : this() => Failure = failure;

    /// <summary>Thrown by each receive instead of an answer, where set.</summary>
    internal Exception? Failure { get; set; }

    /// <summary>Awaited before each receive answers, so a test can hold one open; a receive whose token is cancelled throws.</summary>
    internal Task Gate { get; set; } = Task.CompletedTask;

    /// <summary>The queue the receiver was opened on.</summary>
    internal string? QueueName { get; private set; }

    /// <summary>The options the receiver was opened with.</summary>
    internal ServiceBusReceiverOptions? ReceiverOptions { get; private set; }

    /// <summary>The sequence numbers completed, which deletes a dead letter.</summary>
    internal IReadOnlyList<long> Completed => _receiver.Completed;

    /// <summary>The sequence numbers abandoned, which releases a dead letter's lock.</summary>
    internal IReadOnlyList<long> Abandoned => _receiver.Abandoned;

    /// <summary>The sequence numbers never received.</summary>
    internal IReadOnlyList<long> Waiting => [.. _receiver.Waiting.Select(letter => letter.SequenceNumber)];

    /// <summary>Released each time the receiver is closed, as each purge closes it once.</summary>
    internal SemaphoreSlim Closed => _receiver.Closed;

    /// <inheritdoc/>
    public override ServiceBusReceiver CreateReceiver(string queueName, ServiceBusReceiverOptions options)
    {
        QueueName = queueName;
        ReceiverOptions = options;

        return _receiver;
    }

    private sealed class Receiver(IEnumerable<ServiceBusReceivedMessage> letters, ScriptedDeadLetterQueue queue) : ServiceBusReceiver
    {
        internal Queue<ServiceBusReceivedMessage> Waiting { get; } = new(letters);

        internal List<long> Completed { get; } = [];

        internal List<long> Abandoned { get; } = [];

        internal SemaphoreSlim Closed { get; } = new(0);

        // Null is how the SDK answers an empty queue.
        public override async Task<ServiceBusReceivedMessage?> ReceiveMessageAsync(
            TimeSpan? maxWaitTime = null,
            CancellationToken cancellationToken = default)
        {
            await queue.Gate.WaitAsync(cancellationToken);

            return queue.Failure is { } failure ? throw failure : Waiting.TryDequeue(out var letter) ? letter : null;
        }

        public override Task CompleteMessageAsync(ServiceBusReceivedMessage message, CancellationToken cancellationToken = default)
        {
            Completed.Add(message.SequenceNumber);

            return Task.CompletedTask;
        }

        public override Task AbandonMessageAsync(
            ServiceBusReceivedMessage message,
            IDictionary<string, object>? propertiesToModify = null,
            CancellationToken cancellationToken = default)
        {
            Abandoned.Add(message.SequenceNumber);

            return Task.CompletedTask;
        }

        // The base disposal closes through here, and a double has no link to close.
        public override Task CloseAsync(CancellationToken cancellationToken = default)
        {
            Closed.Release();

            return Task.CompletedTask;
        }
    }
}
