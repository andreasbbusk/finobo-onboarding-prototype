using Polly;

namespace FinoboPlatform.Infrastructure.Http;

/// <summary>Classifies exceptions raised by an outgoing HTTP call.</summary>
internal static class TransientHttpFailure
{
    /// <summary>Whether <paramref name="failure"/> is transient rather than caller cancellation.</summary>
    internal static bool IsTransient(Exception failure, CancellationToken cancellationToken) =>
        failure is HttpRequestException or ExecutionRejectedException
        || (failure is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    /// <summary>Whether <paramref name="failure"/> represents a timeout or rejected execution.</summary>
    internal static bool IsTimeout(Exception failure) =>
        failure is ExecutionRejectedException or OperationCanceledException;
}
