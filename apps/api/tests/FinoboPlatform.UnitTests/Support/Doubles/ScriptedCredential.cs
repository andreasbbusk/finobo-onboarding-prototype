using Azure.Core;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Hands out the scripted tokens in order, repeating the last.</summary>
internal sealed class ScriptedCredential(params string[] tokens) : TokenCredential
{
    private int _issued;

    /// <summary>The scopes the most recent request asked for.</summary>
    internal string[] Requested { get; private set; } = [];

    /// <inheritdoc/>
    public override AccessToken GetToken(
        TokenRequestContext requestContext,
        CancellationToken cancellationToken)
    {
        Requested = requestContext.Scopes;

        var index = Math.Min(Interlocked.Increment(ref _issued) - 1, tokens.Length - 1);

        return new AccessToken(tokens[index], DateTimeOffset.UtcNow.AddHours(1));
    }

    /// <inheritdoc/>
    public override ValueTask<AccessToken> GetTokenAsync(
        TokenRequestContext requestContext,
        CancellationToken cancellationToken) =>
        new(GetToken(requestContext, cancellationToken));
}
