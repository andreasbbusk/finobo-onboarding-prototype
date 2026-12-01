using FinoboPlatform.Core.Sms;
using FinoboPlatform.Core.Sms.Interfaces;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Sms;

/// <summary>
/// The fail-closed stand-in: every send fails and the OTP endpoint answers 500. A code reported sent
/// that never was leaves the caller waiting and the funnel looking healthy.
/// </summary>
internal sealed partial class UnconfiguredSmsClient : ISmsClient
{
    // A field rather than a captured primary-constructor parameter, because the
    // LoggerMessage source generator resolves the logger by looking for one.
    private readonly ILogger<UnconfiguredSmsClient> _logger;

    /// <summary>Creates the stand-in.</summary>
    public UnconfiguredSmsClient(ILogger<UnconfiguredSmsClient> logger) => _logger = logger;

    /// <summary>Sends nothing and reports the failure.</summary>
    public Task<SmsDelivery> SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        LogNoProvider();

        return Task.FromResult(SmsDelivery.Failed(SmsFailureReasons.NotConfigured));
    }

    [LoggerMessage(
        EventId = 23,
        Level = LogLevel.Error,
        Message = "no SMS provider is configured, so nothing was sent")]
    private partial void LogNoProvider();
}
