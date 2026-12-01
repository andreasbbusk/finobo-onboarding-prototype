namespace FinoboPlatform.Core.Modules.Address.Provider;

/// <summary>
/// The outcome of an address-provider call: found, found in part, found nothing, or did not answer. Not a
/// nullable value: a miss raises nothing, only a failure that is ours a Sentry error, and a partial answer is never stored.
/// </summary>
/// <typeparam name="TValue">What the call returns when it finds something.</typeparam>
public sealed record AddressProviderResult<TValue>(TValue? Value, AddressProviderFailure? Failure)
    where TValue : class
{
    /// <summary>False where the call failed or the provider answered in part.</summary>
    public bool IsComplete => Failure is null;

    /// <summary>Why the provider found nothing, where it answered and did.</summary>
    public AddressProviderMiss? Miss { get; init; }
}
