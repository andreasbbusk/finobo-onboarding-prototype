namespace FinoboPlatform.Calculator.Refinancing;

/// <summary>The rules a calculation ran with, so a stored run can be recomputed and A/B variants told apart.</summary>
/// <param name="RulesVersion">The version of the product rules, changed whenever a default changes a figure.</param>
/// <param name="Steps">Every step in the order it runs, each with its strategy.</param>
public sealed record RefinancingComposition(string RulesVersion, IReadOnlyList<CompositionStep> Steps);
