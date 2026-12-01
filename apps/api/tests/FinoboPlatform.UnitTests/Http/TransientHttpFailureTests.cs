using FinoboPlatform.Infrastructure.Http;
using Polly.Timeout;
using Xunit;

namespace FinoboPlatform.UnitTests.Http;

/// <summary>Which HTTP pipeline exceptions are transient and which represent timeouts.</summary>
public sealed class TransientHttpFailureTests
{
    [Fact]
    public void A_network_failure_is_transient_but_not_a_timeout()
    {
        var failure = new HttpRequestException("connection refused");

        Assert.True(TransientHttpFailure.IsTransient(failure, CancellationToken.None));
        Assert.False(TransientHttpFailure.IsTimeout(failure));
    }

    [Fact]
    public void A_rejected_execution_is_a_transient_timeout()
    {
        var failure = new TimeoutRejectedException();

        Assert.True(TransientHttpFailure.IsTransient(failure, CancellationToken.None));
        Assert.True(TransientHttpFailure.IsTimeout(failure));
    }

    [Fact]
    public void An_unrequested_cancellation_is_a_transient_timeout()
    {
        var failure = new OperationCanceledException();

        Assert.True(TransientHttpFailure.IsTransient(failure, CancellationToken.None));
        Assert.True(TransientHttpFailure.IsTimeout(failure));
    }

    [Fact]
    public void A_caller_cancellation_is_not_transient()
    {
        using var callerCancellation = new CancellationTokenSource();
        callerCancellation.Cancel();

        Assert.False(
            TransientHttpFailure.IsTransient(
                new OperationCanceledException(callerCancellation.Token),
                callerCancellation.Token));
    }

    [Fact]
    public void An_unrelated_exception_is_not_transient() =>
        Assert.False(
            TransientHttpFailure.IsTransient(
                new InvalidOperationException("not a transport failure"),
                CancellationToken.None));
}
