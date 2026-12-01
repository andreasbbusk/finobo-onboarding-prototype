using Azure.Core;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Throws the given failure on every token request.</summary>
internal sealed class FailingCredential(Exception failure) : TokenCredential
{
    /// <inheritdoc/>
    public override AccessToken GetToken(
        TokenRequestContext requestContext,
        CancellationToken cancellationToken) => throw failure;

    /// <inheritdoc/>
    public override ValueTask<AccessToken> GetTokenAsync(
        TokenRequestContext requestContext,
        CancellationToken cancellationToken) => throw failure;
}
