namespace FinoboPlatform.Core.Modules.Address.Provider;

/// <summary>The snake-case spelling each kind takes in a log line; the casing has no recorded reason.</summary>
public static class AddressProviderFailureKinds
{
    /// <summary>The log spelling of <paramref name="kind"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The kind is not a declared kind.</exception>
    public static string WireValue(AddressProviderFailureKind kind) => kind switch
    {
        AddressProviderFailureKind.Timeout => "timeout",
        AddressProviderFailureKind.Network => "network",
        AddressProviderFailureKind.NotConfigured => "not_configured",
        AddressProviderFailureKind.Http => "http",
        AddressProviderFailureKind.InvalidBody => "invalid_body",
        AddressProviderFailureKind.UnexpectedShape => "unexpected_shape",
        AddressProviderFailureKind.NotFound => "not_found",
        AddressProviderFailureKind.Incomplete => "incomplete",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
