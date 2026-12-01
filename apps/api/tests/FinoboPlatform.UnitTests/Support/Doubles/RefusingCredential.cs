using Azure.Core;
using Azure.Identity;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Fails like a credential chain with nothing configured, counting refusals.</summary>
internal sealed class RefusingCredential : TokenCredential
{
    private int _refusals;

    /// <summary>How many token requests have been refused.</summary>
    internal int Refusals => Volatile.Read(ref _refusals);

    /// <inheritdoc/>
    /// <exception cref="CredentialUnavailableException">Always.</exception>
    public override AccessToken GetToken(
        TokenRequestContext requestContext,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _refusals);

        throw new CredentialUnavailableException("No managed identity is available.");
    }

    /// <inheritdoc/>
    public override ValueTask<AccessToken> GetTokenAsync(
        TokenRequestContext requestContext,
        CancellationToken cancellationToken) =>
        new(GetToken(requestContext, cancellationToken));
}
