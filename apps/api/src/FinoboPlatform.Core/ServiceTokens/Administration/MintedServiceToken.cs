namespace FinoboPlatform.Core.ServiceTokens.Administration;

/// <summary>A token that has just been minted.</summary>
/// <param name="Id">The id <c>revoke</c> takes.</param>
/// <param name="Token">
/// The plaintext, which exists only here — the database holds its SHA-256 alone, so a
/// caller that does not show it has minted a dead token.
/// </param>
public sealed record MintedServiceToken(Guid Id, string Token);
