using FinoboPlatform.Core.Sms;
using FinoboPlatform.Core.Sms.Interfaces;
using FinoboPlatform.UnitTests.Sms;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>The SMS port, scripted and keeping every message; <see cref="InMobileSmsClientTests"/> covers the real client.</summary>
internal sealed class ScriptedSmsClient(SmsDelivery? delivery = null) : ISmsClient
{
    private readonly List<SmsMessage> _sent = [];

    /// <summary>Every message the service asked to have sent.</summary>
    internal IReadOnlyList<SmsMessage> Sent => _sent;

    /// <summary>Records the message and answers with the scripted delivery.</summary>
    public Task<SmsDelivery> SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        _sent.Add(message);

        return Task.FromResult(delivery ?? SmsDelivery.Sent);
    }
}
