using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Email.Interfaces;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Email;

/// <summary>The fail-closed stand-in: with no provider, every send fails.</summary>
// Reporting a send that never happened would leave the flow looking healthy while no mail arrives.
internal sealed partial class UnconfiguredEmailClient : IEmailClient
{
    // A field rather than a captured primary-constructor parameter, because the
    // LoggerMessage source generator resolves the logger by looking for one.
    private readonly ILogger<UnconfiguredEmailClient> _logger;

    /// <summary>Creates the stand-in.</summary>
    public UnconfiguredEmailClient(ILogger<UnconfiguredEmailClient> logger) => _logger = logger;

    /// <summary>Sends nothing and reports the failure.</summary>
    public Task<EmailDelivery> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        LogNoProvider();

        return Task.FromResult(EmailDelivery.Failed(EmailFailureReasons.NotConfigured));
    }

    [LoggerMessage(
        EventId = 27,
        Level = LogLevel.Error,
        Message = "no email provider is configured, so nothing was sent")]
    private partial void LogNoProvider();
}
