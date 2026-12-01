namespace FinoboPlatform.Core.Identity.Failures;

/// <summary>A failed identity-provider call.</summary>
/// <param name="Status">The HTTP status, or <c>null</c> for no answer or an unparseable body.</param>
/// <param name="Code">The provider's error code, if any.</param>
public sealed record IdentityFailure(int? Status, string? Code)
{
    /// <summary>The transport exception behind a statusless failure, for diagnostics only.</summary>
    // Not positional, so the classifier cannot come to depend on it.
    public Exception? Cause { get; init; }
}
