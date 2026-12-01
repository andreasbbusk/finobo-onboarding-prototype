using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Sessions;

namespace FinoboPlatform.Core.Identity.Results;

/// <summary>The outcome of one registration step, which carries a handle even when refused.</summary>
/// <param name="ContinuationToken">The handle the next call must present, refusals included; null where none came back.</param>
/// <param name="Session">The session, on the step that finished the registration; null on every other.</param>
/// <param name="CodeRefused">Whether the code step refused, the only refusal an attempt is charged for.</param>
public sealed record RegistrationResult(
    string? ContinuationToken,
    IdentitySession? Session,
    IdentityFailure? Failure,
    bool CodeRefused = false);
