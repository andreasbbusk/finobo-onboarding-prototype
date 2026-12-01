namespace FinoboPlatform.Core.Email;

/// <summary>What became of one send.</summary>
/// <param name="Delivered">Whether the provider accepted the message.</param>
/// <param name="Reason">One of <see cref="EmailFailureReasons"/>, never provider prose — it reaches a log line.</param>
/// <param name="ProviderStatus">The status the provider answered with, absent for a transport failure.</param>
public sealed record EmailDelivery(bool Delivered, string? Reason = null, int? ProviderStatus = null)
{
    /// <summary>The provider accepted the message.</summary>
    public static EmailDelivery Sent { get; } = new(Delivered: true);

    /// <summary>The provider did not, for <paramref name="reason"/>.</summary>
    public static EmailDelivery Failed(string reason, int? providerStatus = null) => new(Delivered: false, reason, providerStatus);
}
