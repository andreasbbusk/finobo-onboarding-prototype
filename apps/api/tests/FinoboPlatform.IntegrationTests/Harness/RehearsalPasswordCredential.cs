using Azure.Core;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>A fixed password in place of an access token, for rehearsing external mode locally.</summary>
internal sealed class RehearsalPasswordCredential(string password) : TokenCredential
{
    /// <inheritdoc/>
    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
        new(password, DateTimeOffset.MaxValue);

    /// <inheritdoc/>
    public override ValueTask<AccessToken> GetTokenAsync(
        TokenRequestContext requestContext,
        CancellationToken cancellationToken) =>
        ValueTask.FromResult(GetToken(requestContext, cancellationToken));
}
