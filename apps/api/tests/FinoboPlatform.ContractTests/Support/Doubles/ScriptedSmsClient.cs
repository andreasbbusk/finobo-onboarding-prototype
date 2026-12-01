using FinoboPlatform.Core.Sms;
using FinoboPlatform.Core.Sms.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// Stands in for the SMS provider, so the endpoints can be exercised without one. The
/// client's own behaviour against inMobile is <c>InMobileSmsClientTests</c>'s subject.
/// </summary>
internal sealed class ScriptedSmsClient : ISmsClient
{
    private readonly List<SmsMessage> _sent = [];

    /// <summary>What the endpoints asked to have sent.</summary>
    internal IReadOnlyList<SmsMessage> Sent => _sent;

    /// <summary>Answered instead of a successful delivery, for the failure path.</summary>
    internal SmsDelivery Delivery { get; set; } = SmsDelivery.Sent;

    /// <summary>The code in the message that went out last: its first run of digits.</summary>
    internal string LastCode() =>
        System.Text.RegularExpressions.Regex.Match(_sent[^1].Body, @"\d+").Value;

    public Task<SmsDelivery> SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        _sent.Add(message);

        return Task.FromResult(Delivery);
    }
}
