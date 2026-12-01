using FinoboPlatform.Core.Identity;

namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>One registration the provider has mailed a code for; the provider holds the code.</summary>
/// <param name="Id">The opaque handle the caller presents beside the code.</param>
/// <param name="Kind">Which confirm endpoint may finish it.</param>
/// <param name="Address">Where the code was mailed, and the address the account will sign in with.</param>
/// <param name="ContinuationToken">The provider's handle on the unfinished flow, replaced by every answer.</param>
/// <param name="Attempts">Wrong codes presented so far.</param>
/// <param name="ExpiresAt">When this platform stops presenting codes for the flow.</param>
/// <param name="Name">Read off the person row, never stored on the flow; null on start and where either half is missing.</param>
public sealed record PendingSignUp(
    Guid Id,
    SignUpFlowKind Kind,
    Guid PersonId,
    string Address,
    string ContinuationToken,
    int Attempts,
    DateTimeOffset ExpiresAt,
    AccountName? Name = null);
