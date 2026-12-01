namespace FinoboPlatform.Core.Modules.Address.Provider;

/// <summary>Names each state of <see cref="AddressProviderResult{TValue}"/> for its call sites.</summary>
public static class AddressProviderResults
{
    /// <summary>The provider answered, and found something.</summary>
    public static AddressProviderResult<TValue> Found<TValue>(TValue value)
        where TValue : class =>
        new(value, Failure: null);

    /// <summary>The provider answered with what it found, and said part of it is missing.</summary>
    public static AddressProviderResult<TValue> Partial<TValue>(TValue value)
        where TValue : class =>
        new(value, new AddressProviderFailure(AddressProviderFailureKind.Incomplete));

    /// <summary>The provider answered, and has nothing at that key.</summary>
    public static AddressProviderResult<TValue> Missing<TValue>(AddressProviderMiss miss)
        where TValue : class =>
        new(Value: null, Failure: null) { Miss = miss };

    /// <summary>The provider did not answer.</summary>
    public static AddressProviderResult<TValue> Failed<TValue>(AddressProviderFailure failure)
        where TValue : class =>
        new(Value: null, failure);
}
