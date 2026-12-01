using Azure.Core;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Always the same token, without a network.</summary>
internal sealed class StubCredential : TokenCredential
{
    private static readonly AccessToken Token = new("stub", DateTimeOffset.MaxValue);

    /// <inheritdoc/>
    public override AccessToken GetToken(
        TokenRequestContext requestContext,
        CancellationToken cancellationToken) => Token;

    /// <inheritdoc/>
    public override ValueTask<AccessToken> GetTokenAsync(
        TokenRequestContext requestContext,
        CancellationToken cancellationToken) => new(Token);
}
