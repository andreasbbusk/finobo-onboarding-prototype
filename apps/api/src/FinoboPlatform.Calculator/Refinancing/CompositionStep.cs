using FinoboPlatform.Calculator.Refinancing.Profiles;

namespace FinoboPlatform.Calculator.Refinancing;

/// <summary>One step of a calculation and the strategy it ran with.</summary>
/// <param name="Step">The step's name, which also names its slot on the builder.</param>
/// <param name="Strategy">The strategy's type name.</param>
public sealed record CompositionStep(string Step, string Strategy)
{
    /// <summary>The step that prices today's loans.</summary>
    public const string CurrentPayment = nameof(CurrentPayment);

    /// <summary>The step that turns today's debt into the new loan's.</summary>
    public const string DebtConversion = nameof(DebtConversion);

    /// <summary>The step that decides, for each profile, which loans move into its new loan.</summary>
    public const string LoanSelection = nameof(LoanSelection);

    /// <summary>The step that prices the new loan of one risk profile.</summary>
    public static string Profile(RiskProfile risk) => $"{risk}Profile";

    /// <summary>The named step, run with <paramref name="strategy"/>.</summary>
    public static CompositionStep Of(string step, object strategy) => new(step, strategy.GetType().Name);
}
