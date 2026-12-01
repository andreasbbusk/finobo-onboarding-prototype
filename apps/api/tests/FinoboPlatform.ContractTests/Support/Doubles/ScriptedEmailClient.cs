using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Email.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for the email provider, so the endpoints can be exercised without one.</summary>
internal sealed class ScriptedEmailClient : IEmailClient
{
    private readonly List<EmailMessage> _sent = [];

    /// <summary>What the endpoints asked to have sent.</summary>
    internal IReadOnlyList<EmailMessage> Sent => _sent;

    /// <summary>Answered instead of a successful delivery, for the failure path.</summary>
    internal EmailDelivery Delivery { get; set; } = EmailDelivery.Sent;

    /// <summary>Records the message and answers <see cref="Delivery"/>.</summary>
    public Task<EmailDelivery> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        _sent.Add(message);

        return Task.FromResult(Delivery);
    }
}
