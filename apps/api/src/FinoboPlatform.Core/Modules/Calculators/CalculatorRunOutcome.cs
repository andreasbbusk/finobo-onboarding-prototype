using System.Diagnostics.CodeAnalysis;

namespace FinoboPlatform.Core.Modules.Calculators;

/// <summary>
/// The outcome of persisting one calculator run. A value rather than a throw, because what a
/// refusal <em>means</em> is the caller's decision: it answers 200 with <c>persisted: false</c>.
/// </summary>
/// <param name="Failure">Why the database refused it, or null where it did not.</param>
public sealed record CalculatorRunOutcome(CalculatorRunFailure? Failure)
{
    /// <summary>The run, its audit and its figures are in.</summary>
    public static CalculatorRunOutcome Written { get; } = new(Failure: null);

    /// <summary>Whether the run was stored.</summary>
    [MemberNotNullWhen(false, nameof(Failure))]
    public bool IsPersisted => Failure is null;
}
