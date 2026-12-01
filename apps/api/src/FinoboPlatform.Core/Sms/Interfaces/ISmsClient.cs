namespace FinoboPlatform.Core.Sms.Interfaces;

/// <summary>Sends one text message, behind a port <c>Core</c> owns so no service sees the provider.</summary>
public interface ISmsClient
{
    /// <summary>
    /// Sends the message. Never throws for a delivery failure — an exception would carry
    /// provider detail onto a path that must stay free of the recipient and the code.
    /// </summary>
    /// <returns>The outcome, with a <see cref="SmsFailureReasons">reason</see> when it failed.</returns>
    Task<SmsDelivery> SendAsync(SmsMessage message, CancellationToken cancellationToken);
}
