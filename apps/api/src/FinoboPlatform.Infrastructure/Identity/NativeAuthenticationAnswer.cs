using System.Diagnostics.CodeAnalysis;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Infrastructure.Identity.Payloads;

namespace FinoboPlatform.Infrastructure.Identity;

/// <summary>One native-authentication answer; a refusal keeps its body for the next continuation token.</summary>
/// <param name="Payload">The body, or null where it was unreadable or absent.</param>
/// <param name="Failure">The refusal, or null where the tenant answered 2xx.</param>
internal sealed record NativeAuthenticationAnswer(
    NativeAuthenticationPayload? Payload,
    IdentityFailure? Failure)
{
    /// <summary>Whether the tenant accepted the step.</summary>
    [MemberNotNullWhen(false, nameof(Failure))]
    [MemberNotNullWhen(true, nameof(Payload))]
    public bool IsSuccess => Failure is null && Payload is not null;
}
