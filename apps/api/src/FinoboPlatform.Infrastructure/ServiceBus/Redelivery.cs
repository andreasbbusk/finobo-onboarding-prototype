namespace FinoboPlatform.Infrastructure.ServiceBus;

/// <summary>How a processor gives a failed message another delivery: a doubling wait under its lock, and a dead letter on the queue's last.</summary>
public static class Redelivery
{
    /// <summary>The dead-letter reason for a message no delivery can complete.</summary>
    public const string RejectedReason = "rejected";

    /// <summary>The dead-letter reason for a message that still failed on the queue's last delivery.</summary>
    public const string RetriesExhaustedReason = "retries-exhausted";

    private static readonly TimeSpan FirstBackoff = TimeSpan.FromMinutes(1);

    // Covers the calls between the waits, and in a session queue the later messages of the session.
    private static readonly TimeSpan LockRenewalMargin = TimeSpan.FromMinutes(30);

    /// <summary>The wait after failed delivery <paramref name="deliveryCount"/>: 1, 2, 4, 8, then 16 minutes.</summary>
    public static TimeSpan Backoff(int deliveryCount) => FirstBackoff * Math.Pow(2, deliveryCount - 1);

    /// <summary>How long a processor renews a message's lock: past every wait before the queue's last delivery.</summary>
    // The waits double, so they add up to the one after the last delivery less the first.
    public static TimeSpan LockRenewal(int maxDeliveryCount) => Backoff(maxDeliveryCount) - FirstBackoff + LockRenewalMargin;
}
