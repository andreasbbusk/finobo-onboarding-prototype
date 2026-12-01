namespace FinoboPlatform.ContractTests.Support.Probes;

/// <summary><see cref="ProbeShape"/> plus an unpublished property, the drift <c>unevaluatedProperties</c> catches.</summary>
internal sealed record GrownProbeShape(string Status, string Grown);
