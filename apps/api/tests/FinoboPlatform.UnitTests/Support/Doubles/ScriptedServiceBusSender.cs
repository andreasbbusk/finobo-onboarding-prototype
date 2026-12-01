using Azure.Messaging.ServiceBus;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>A sender that records each message and answers from a script, with no broker behind it.</summary>
internal sealed class ScriptedServiceBusSender(Func<CancellationToken, Task> send) : ServiceBusSender
{
    private readonly List<ServiceBusMessage> _sent = [];

    /// <summary>Every message a send was attempted with.</summary>
    internal IReadOnlyList<ServiceBusMessage> Sent => _sent;

    /// <summary>A sender every send succeeds on.</summary>
    internal static ScriptedServiceBusSender Accepting() => new(_ => Task.CompletedTask);

    /// <summary>A sender every send fails on with <paramref name="failure"/>.</summary>
    internal static ScriptedServiceBusSender Failing(Exception failure) => new(_ => Task.FromException(failure));

    /// <inheritdoc/>
    public override Task SendMessageAsync(ServiceBusMessage message, CancellationToken cancellationToken = default)
    {
        _sent.Add(message);

        return send(cancellationToken);
    }
}
