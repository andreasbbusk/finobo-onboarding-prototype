namespace FinoboPlatform.Core.Modules.Calculators.Refinancing;

/// <summary>The base data of one refinancing calculation, as the caller holds it.</summary>
/// <param name="Property">The property the loans are secured on.</param>
/// <param name="Loans">The customer's loans; per-loan results come back in this order.</param>
public sealed record RefinancingRequest(CalculatorProperty Property, IReadOnlyList<StatedLoan> Loans);
