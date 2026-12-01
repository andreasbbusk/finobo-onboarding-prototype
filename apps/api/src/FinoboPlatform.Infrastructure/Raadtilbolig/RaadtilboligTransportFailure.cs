using FinoboPlatform.Core.Modules.Address.Provider;
using FinoboPlatform.Infrastructure.Http;

namespace FinoboPlatform.Infrastructure.Raadtilbolig;

/// <summary>The one reading of a transport failure, so every provider call agrees on what a stall is.</summary>
internal static class RaadtilboligTransportFailure
{
    /// <summary>Whether <paramref name="failure"/> is the transport rather than the provider.</summary>
    // An unrequested OperationCanceledException is also classified as a timeout; a cancellation
    // the caller asked for propagates instead.
    internal static bool IsTransport(Exception failure, CancellationToken cancellationToken) =>
        TransientHttpFailure.IsTransient(failure, cancellationToken);

    /// <summary>The failure as its kind: a stall is a timeout, anything else the network.</summary>
    internal static RaadtilboligException AsException(Exception failure) =>
        new(
            TransientHttpFailure.IsTimeout(failure)
                ? AddressProviderFailureKind.Timeout
                : AddressProviderFailureKind.Network,
            innerException: failure);
}
