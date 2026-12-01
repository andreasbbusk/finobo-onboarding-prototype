namespace FinoboPlatform.Core.Email.Interfaces;

/// <summary>Sends one transactional email, behind a port <c>Core</c> owns so no service sees the provider.</summary>
public interface IEmailClient
{
    /// <summary>Sends the message, and never throws for a delivery failure.</summary>
    /// <returns>The outcome, with a <see cref="EmailFailureReasons">reason</see> when it failed.</returns>
    Task<EmailDelivery> SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
