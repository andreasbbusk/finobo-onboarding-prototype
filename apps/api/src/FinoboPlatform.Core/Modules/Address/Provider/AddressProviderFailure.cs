namespace FinoboPlatform.Core.Modules.Address.Provider;

/// <summary>A failed address-provider call, reduced to what an operator needs to act on.</summary>
public sealed record AddressProviderFailure(AddressProviderFailureKind Kind)
{
    /// <summary>The status the provider answered with, where it answered at all.</summary>
    public int? Status { get; init; }

    /// <summary>
    /// <c>path:code</c> pairs for a payload whose shape changed. Paths and codes only: this
    /// record is logged, and a value here would put a customer's address in the log.
    /// </summary>
    public IReadOnlyList<string>? Issues { get; init; }

    /// <summary>The transport exception behind the failure, for diagnostics only.</summary>
    public Exception? Cause { get; init; }

    /// <summary>Whether the provider is at fault: it timed out, could not be reached, or answered 5xx.</summary>
    public bool IsOutage =>
        Kind is AddressProviderFailureKind.Timeout or AddressProviderFailureKind.Network
        || (Kind is AddressProviderFailureKind.Http && Status >= 500);
}
