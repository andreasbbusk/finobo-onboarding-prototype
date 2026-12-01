using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Email.Interfaces;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Email;

/// <summary>The development stand-in: logs the message instead of sending it.</summary>
// The recipient is left off the line: the body carries the code, and a code beside an
// address is the one pairing this path may never log.
internal sealed partial class LoggingEmailClient : IEmailClient
{
    // A field rather than a captured primary-constructor parameter, because the
    // LoggerMessage source generator resolves the logger by looking for one.
    private readonly ILogger<LoggingEmailClient> _logger;

    /// <summary>Creates the stand-in.</summary>
    public LoggingEmailClient(ILogger<LoggingEmailClient> logger) => _logger = logger;

    /// <summary>Logs the message instead of sending it, and reports it delivered.</summary>
    public Task<EmailDelivery> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        LogNotSent(message.Subject, message.Html);

        return Task.FromResult(EmailDelivery.Sent);
    }

    [LoggerMessage(
        EventId = 26,
        Level = LogLevel.Information,
        Message = "Email (dev stub — not sent) {Subject} {Html}")]
    private partial void LogNotSent(string subject, string html);
}
