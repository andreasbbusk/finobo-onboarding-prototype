using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Email.Interfaces;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Email;

/// <summary>Sends email through the Resend SDK, answering every failure as an <see cref="EmailDelivery"/>.</summary>
// Not in Infrastructure: the SDK depends on Microsoft.AspNetCore.WebUtilities, which
// Infrastructure's MustNotReference forbids (FINOBO001).
internal sealed partial class ResendEmailClient : IEmailClient
{
    private readonly Resend.IResend _resend;

    private readonly IReadOnlyDictionary<EmailKind, string> _senders;

    // A field rather than a captured primary-constructor parameter, because the
    // LoggerMessage source generator resolves the logger by looking for one.
    private readonly ILogger<ResendEmailClient> _logger;

    /// <summary>Creates the client for a verified address per kind of mail.</summary>
    /// <param name="senders">An address for every <see cref="EmailKind"/>.</param>
    internal ResendEmailClient(
        Resend.IResend resend,
        IReadOnlyDictionary<EmailKind, string> senders,
        ILogger<ResendEmailClient> logger)
    {
        _resend = resend;
        _senders = senders;
        _logger = logger;
    }

    /// <summary>Sends one message, and logs any failure.</summary>
    public async Task<EmailDelivery> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var delivery = await AttemptAsync(message, cancellationToken);
        if (!delivery.Delivered)
        {
            LogSendFailed(delivery.Reason, delivery.ProviderStatus);
        }

        return delivery;
    }

    /// <summary>Makes the call, and never throws for a delivery failure.</summary>
    /// <returns>The delivery, or a failure carrying the reason it was classified as.</returns>
    private async Task<EmailDelivery> AttemptAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        try
        {
            await SendToResendAsync(message, cancellationToken);

            return EmailDelivery.Sent;
        }
        catch (Resend.ResendException failure) when (failure.ErrorType == Resend.ErrorType.HttpSendFailed)
        {
            return EmailDelivery.Failed(EmailFailureReasons.RequestFailed);
        }
        catch (Resend.ResendException failure)
        {
            return EmailDelivery.Failed(EmailFailureReasons.HttpError, (int?)failure.StatusCode);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The SDK rethrows HttpClient's deadline unwrapped, so it lands here; the caller's own propagates.
            return EmailDelivery.Failed(EmailFailureReasons.Timeout);
        }
    }

    private Task<Resend.ResendResponse<Guid>> SendToResendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var email = new Resend.EmailMessage
        {
            From = _senders[message.Kind],
            Subject = message.Subject,
            HtmlBody = message.Html,
        };
        email.To.Add(message.To);

        return _resend.EmailSendAsync(message.IdempotencyKey, email, cancellationToken);
    }

    // The reason and status only: the recipient is personal data and the body carries the
    // code the send exists to deliver.
    [LoggerMessage(
        EventId = 25,
        Level = LogLevel.Error,
        Message = "Resend refused an email {Reason} {ProviderStatus}")]
    private partial void LogSendFailed(string? reason, int? providerStatus);
}
