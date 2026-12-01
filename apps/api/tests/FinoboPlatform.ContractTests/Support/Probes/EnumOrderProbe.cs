namespace FinoboPlatform.ContractTests.Support.Probes;

/// <summary>
/// Pins the nullable-enum injection: the nullable <see cref="ProbeRateType"/> comes first, the order
/// that makes the emitter put <c>null</c> in the shared enum. Reversed, it passes without the transformer.
/// </summary>
internal sealed record EnumOrderProbe(ProbeRateType? MaybeRate, ProbeRateType Rate);
