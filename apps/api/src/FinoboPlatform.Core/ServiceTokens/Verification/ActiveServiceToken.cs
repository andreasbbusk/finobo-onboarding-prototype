namespace FinoboPlatform.Core.ServiceTokens.Verification;

/// <summary>An active token, narrowed to what the guard hot path decides on.</summary>
/// <param name="Id">The row to stamp once the token is accepted.</param>
/// <param name="ExpiresAt">The optional hard expiry, which the verifier enforces.</param>
public sealed record ActiveServiceToken(Guid Id, DateTimeOffset? ExpiresAt);
