namespace FinoboPlatform.Core.Modules.Address.Provider;

/// <summary>Why an address-provider call did not produce a whole answer.</summary>
public enum AddressProviderFailureKind
{
    /// <summary>The call was abandoned before the provider answered.</summary>
    Timeout,

    /// <summary>The provider could not be reached at all.</summary>
    Network,

    /// <summary>The integration has no credentials, so no call was made.</summary>
    NotConfigured,

    /// <summary>The provider answered with a status we cannot use.</summary>
    Http,

    /// <summary>The provider answered 2xx with a body that is not JSON.</summary>
    InvalidBody,

    /// <summary>The provider answered with JSON that no longer binds.</summary>
    UnexpectedShape,

    /// <summary>The value could not be put in the URL at all — empty, or dot-only.</summary>
    NotFound,

    /// <summary>The provider answered, and said part of the answer is missing.</summary>
    Incomplete,
}
