using System.Diagnostics.CodeAnalysis;
using FinoboPlatform.Core.Identity.Failures;

namespace FinoboPlatform.Core.Identity.Results;

/// <summary>The outcome of an identity-provider call that returns nothing.</summary>
public sealed record IdentityResult(IdentityFailure? Failure)
{
    /// <summary>The provider accepted the call.</summary>
    public static IdentityResult Success { get; } = new(Failure: null);

    /// <summary>Whether the provider accepted the call.</summary>
    [MemberNotNullWhen(false, nameof(Failure))]
    public bool IsSuccess => Failure is null;
}
