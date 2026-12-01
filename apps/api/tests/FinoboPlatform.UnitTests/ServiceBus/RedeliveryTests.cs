using FinoboPlatform.Infrastructure.ServiceBus;
using Xunit;

namespace FinoboPlatform.UnitTests.ServiceBus;

public sealed class RedeliveryTests
{
    [Fact]
    public void The_wait_doubles_from_one_minute_after_each_failed_delivery_before_the_sixth()
    {
        Assert.Equal([1d, 2d, 4d, 8d, 16d], Enumerable.Range(1, 5).Select(deliveryCount => Redelivery.Backoff(deliveryCount).TotalMinutes));
    }

    [Fact]
    public void A_lock_is_renewed_past_every_wait_before_the_last_delivery()
    {
        Assert.True(Redelivery.LockRenewal(6) > TimeSpan.FromMinutes(1 + 2 + 4 + 8 + 16));
    }
}
