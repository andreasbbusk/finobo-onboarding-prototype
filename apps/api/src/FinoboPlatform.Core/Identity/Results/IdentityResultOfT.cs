using FinoboPlatform.Core.Identity.Failures;

namespace FinoboPlatform.Core.Identity.Results;

/// <summary>The outcome of an identity-provider call that returns a value.</summary>
public sealed record IdentityResult<TValue>(TValue? Value, IdentityFailure? Failure)
    where TValue : class;
