using FinoboPlatform.Infrastructure.Otp;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Otp;

/// <summary>
/// The per-number counters, which are the whole OTP quota, tested directly because requests share
/// them under a lock.
/// </summary>
public sealed class OtpAttemptStoreTests
{
    private const string Phone = "+4522334455";

    private const string OtherPhone = "+4533445566";

    private static readonly DateTimeOffset Now = new(2026, 8, 23, 12, 0, 0, TimeSpan.Zero);

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan Day = TimeSpan.FromHours(24);

    [Fact]
    public void Counts_sends_from_one()
    {
        var store = Store(out _);

        Assert.Equal(1, store.CountSend(Phone, Window).Count);
        Assert.Equal(2, store.CountSend(Phone, Window).Count);
        Assert.Equal(3, store.CountSend(Phone, Window).Count);
    }

    [Fact]
    public void Counts_each_number_separately()
    {
        var store = Store(out _);

        store.CountSend(Phone, Window);
        store.CountSend(Phone, Window);

        Assert.Equal(1, store.CountSend(OtherPhone, Window).Count);
    }

    [Fact]
    public void Keeps_sends_and_verify_attempts_apart()
    {
        var store = Store(out _);

        store.CountSend(Phone, Window);
        store.CountSend(Phone, Window);

        Assert.Equal(1, store.CountVerifyAttempt(Phone, Window));
        Assert.Equal(0, VerifyAttemptsAfterClear(store));
    }

    [Fact]
    public void Keeps_the_five_minute_and_daily_counters_for_one_number_apart()
    {
        var store = Store(out _);

        store.CountVerifyAttempt(Phone, Window);
        store.CountVerifyAttempt(Phone, Window);
        store.CountVerifyAttempt(Phone, Day);

        Assert.Equal(2, store.VerifyAttempts(Phone, Window));
        Assert.Equal(1, store.VerifyAttempts(Phone, Day));
    }

    [Fact]
    public void Clearing_one_window_leaves_the_numbers_other_window_alone()
    {
        var store = Store(out _);

        store.CountVerifyAttempt(Phone, Window);
        store.CountVerifyAttempt(Phone, Day);
        store.ClearVerifyAttempts(Phone, Window);

        Assert.Equal(1, store.VerifyAttempts(Phone, Day));
    }

    [Fact]
    public void A_refunded_send_is_not_counted()
    {
        var store = Store(out _);

        store.CountSend(Phone, Day);
        var (_, windowEnd) = store.CountSend(Phone, Day);
        store.RefundSend(Phone, Day, windowEnd);

        Assert.Equal(1, store.Sends(Phone, Day));
    }

    [Fact]
    public void A_refund_for_a_window_that_has_closed_leaves_the_next_window_alone()
    {
        var store = Store(out var clock);

        var (_, closedWindowEnd) = store.CountSend(Phone, Day);
        clock.Advance(Day);
        store.CountSend(Phone, Day);
        store.RefundSend(Phone, Day, closedWindowEnd);

        Assert.Equal(1, store.Sends(Phone, Day));
    }

    [Fact]
    public void A_refund_leaves_the_window_where_the_first_send_opened_it()
    {
        var store = Store(out var clock);

        var (_, windowEnd) = store.CountSend(Phone, Window);
        store.RefundSend(Phone, Window, windowEnd);
        clock.Advance(TimeSpan.FromMinutes(4));
        store.CountSend(Phone, Window);
        clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(1, store.CountSend(Phone, Window).Count);
    }

    [Fact]
    public void Reports_no_verify_attempts_for_a_number_that_has_none() =>
        Assert.Equal(0, Store(out _).VerifyAttempts(Phone, Window));

    [Fact]
    public void Reports_the_verify_attempts_recorded_so_far()
    {
        var store = Store(out _);

        store.CountVerifyAttempt(Phone, Window);
        store.CountVerifyAttempt(Phone, Window);

        Assert.Equal(2, store.VerifyAttempts(Phone, Window));
    }

    [Fact]
    public void Clearing_verify_attempts_starts_the_next_count_from_one()
    {
        var store = Store(out _);

        store.CountVerifyAttempt(Phone, Window);
        store.ClearVerifyAttempts(Phone, Window);

        Assert.Equal(1, store.CountVerifyAttempt(Phone, Window));
    }

    [Fact]
    public void A_window_that_has_elapsed_starts_again()
    {
        var store = Store(out var clock);

        store.CountSend(Phone, Window);
        store.CountSend(Phone, Window);
        clock.Advance(Window);

        Assert.Equal(1, store.CountSend(Phone, Window).Count);
    }

    [Fact]
    public void A_window_still_open_keeps_counting()
    {
        var store = Store(out var clock);

        store.CountSend(Phone, Window);
        clock.Advance(Window - TimeSpan.FromSeconds(1));

        Assert.Equal(2, store.CountSend(Phone, Window).Count);
    }

    [Fact]
    public void A_second_request_does_not_extend_the_window()
    {
        var store = Store(out var clock);

        store.CountSend(Phone, Window);
        clock.Advance(TimeSpan.FromMinutes(4));
        store.CountSend(Phone, Window);
        clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(1, store.CountSend(Phone, Window).Count);
    }

    [Fact]
    public void Verify_attempts_from_an_elapsed_window_read_as_none()
    {
        var store = Store(out var clock);

        store.CountVerifyAttempt(Phone, Window);
        clock.Advance(Window);

        Assert.Equal(0, store.VerifyAttempts(Phone, Window));
    }

    [Fact]
    public async Task Concurrent_increments_are_all_counted()
    {
        var store = Store(out _);
        const int Callers = 64;

        var counted = await Task.WhenAll(Enumerable.Range(0, Callers).Select(_ =>
            Task.Run(() => store.CountVerifyAttempt(Phone, Window), TestContext.Current.CancellationToken)));

        Assert.Equal(Callers, store.VerifyAttempts(Phone, Window));
        Assert.Equal(Enumerable.Range(1, Callers), [.. counted.Order()]);
    }

    private static int VerifyAttemptsAfterClear(InMemoryOtpAttemptStore store)
    {
        store.ClearVerifyAttempts(Phone, Window);

        return store.VerifyAttempts(Phone, Window);
    }

    private static InMemoryOtpAttemptStore Store(out MovableClock clock)
    {
        clock = new MovableClock(Now);

        return new InMemoryOtpAttemptStore(clock);
    }
}
