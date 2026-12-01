using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Email.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>A stand-in for the email port that keeps every message it was handed.</summary>
internal sealed class ScriptedEmailClient : IEmailClient
{
    private readonly List<EmailMessage> _sent = [];

    /// <summary>Every message it was handed, in order.</summary>
    internal IReadOnlyList<EmailMessage> Sent => _sent;

    /// <summary>Answered instead of a successful delivery, for the failure path.</summary>
    internal EmailDelivery Delivery { get; set; } = EmailDelivery.Sent;

    /// <summary>Records the message and answers <see cref="Delivery"/>.</summary>
    public Task<EmailDelivery> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        _sent.Add(message);

        return Task.FromResult(Delivery);
    }
}
