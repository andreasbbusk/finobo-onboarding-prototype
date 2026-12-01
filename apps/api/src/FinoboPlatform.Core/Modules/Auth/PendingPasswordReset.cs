namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>One password reset the provider has mailed a code for; the provider holds the code.</summary>
/// <param name="Id">The opaque handle the caller presents beside the code.</param>
/// <param name="Address">Where the code was mailed, and the address the account signs back in with.</param>
/// <param name="ContinuationToken">The provider's handle on the unfinished flow, replaced by every answer.</param>
/// <param name="Attempts">Wrong codes presented so far.</param>
public sealed record PendingPasswordReset(
    Guid Id,
    Guid PersonId,
    string Address,
    string ContinuationToken,
    int Attempts,
    DateTimeOffset ExpiresAt);
