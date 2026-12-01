namespace FinoboPlatform.Core.Modules.Calculators;

/// <summary>One completed refinancing calculator run, as the caller is told about it.</summary>
/// <param name="Figures">The figures to show.</param>
/// <param name="LoanCounts">The loan counts to show, which are never stored.</param>
/// <param name="Persisted">
/// Whether the run was stored for the person. <see langword="false"/> means the figures are right but were not stored.
/// </param>
public sealed record RefinancingCalculatorRun(RefinancingFigures Figures, LoanCounts LoanCounts, bool Persisted);
