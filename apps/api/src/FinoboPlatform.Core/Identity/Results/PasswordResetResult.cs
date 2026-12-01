using System.Diagnostics.CodeAnalysis;
using FinoboPlatform.Core.Identity.Failures;

namespace FinoboPlatform.Core.Identity.Results;

/// <summary>The outcome of one password-reset step, which carries a handle even when refused.</summary>
/// <param name="ContinuationToken">The handle the next call must present, refusals included; null where none came back.</param>
public sealed record PasswordResetResult(string? ContinuationToken, IdentityFailure? Failure)
{
    /// <summary>Whether the provider accepted the step.</summary>
    [MemberNotNullWhen(false, nameof(Failure))]
    public bool IsSuccess => Failure is null;
}
