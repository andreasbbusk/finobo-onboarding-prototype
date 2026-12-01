using FinoboPlatform.Core.Sms;
using FinoboPlatform.Core.Sms.Interfaces;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Sms;

/// <summary>
/// The prototype's only SMS client: logs the message and reports it delivered. The body is logged whole,
/// code included, and the recipient masked, since the number is the personal data.
/// </summary>
internal sealed partial class LoggingSmsClient : ISmsClient
{
    // A field rather than a captured primary-constructor parameter, because the
    // LoggerMessage source generator resolves the logger by looking for one.
    private readonly ILogger<LoggingSmsClient> _logger;

    /// <summary>Creates the stand-in.</summary>
    public LoggingSmsClient(ILogger<LoggingSmsClient> logger) => _logger = logger;

    /// <summary>Logs the message instead of sending it, and reports it delivered.</summary>
    public Task<SmsDelivery> SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        // CA1873: one allocation per send, and the prototype sends few. A lazily formatted wrapper could be serialized
        // member-wise by the JSON formatter, unmasked number included.
#pragma warning disable CA1873
        LogNotSent(MaskedPhone.Of(message.To), message.Body);
#pragma warning restore CA1873

        return Task.FromResult(SmsDelivery.Sent);
    }

    [LoggerMessage(
        EventId = 22,
        Level = LogLevel.Information,
        Message = "SMS not sent: the prototype has no provider {To} {Body}")]
    private partial void LogNotSent(string to, string body);
}
