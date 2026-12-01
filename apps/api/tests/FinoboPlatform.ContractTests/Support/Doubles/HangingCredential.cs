using Azure.Core;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>An identity endpoint that never answers; ends only on cancellation.</summary>
internal sealed class HangingCredential : TokenCredential
{
    /// <inheritdoc/>
    public override AccessToken GetToken(
        TokenRequestContext requestContext,
        CancellationToken cancellationToken)
    {
        cancellationToken.WaitHandle.WaitOne();
        cancellationToken.ThrowIfCancellationRequested();

        throw new InvalidOperationException("Unreachable: the wait only ends on cancellation.");
    }

    /// <inheritdoc/>
    public override async ValueTask<AccessToken> GetTokenAsync(
        TokenRequestContext requestContext,
        CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);

        throw new InvalidOperationException("Unreachable: the delay only ends on cancellation.");
    }
}
