using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Core.Modules.Calculators;

/// <summary>What a property is worth, with where that figure came from.</summary>
/// <param name="Value">In kroner.</param>
public sealed record CalculatorValuation(decimal Value, ValueSource Source);
