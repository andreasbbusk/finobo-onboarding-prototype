using FinoboPlatform.Core.Primitives;

namespace FinoboPlatform.Core.Modules.Household;

/// <summary>
/// The two income figures a household-member patch may carry, each skippable on its own.
/// A figure not provided keeps whatever the member's current row holds rather than
/// resetting to zero.
/// </summary>
/// <param name="GrossIncomeMonthly">The new gross figure, or the current one when omitted.</param>
/// <param name="NetIncomeMonthly">The new net figure, or the current one when omitted.</param>
public readonly record struct EconomyPatch(
    PatchValue<decimal> GrossIncomeMonthly,
    PatchValue<decimal> NetIncomeMonthly)
{
    /// <summary>
    /// The pair after this patch: a figure not provided keeps
    /// <paramref name="currentGross"/> / <paramref name="currentNet"/>. Callers pass 0
    /// for a member with no row yet.
    /// </summary>
    public (decimal Gross, decimal Net) Resolve(decimal currentGross, decimal currentNet) =>
        (GrossIncomeMonthly.OrExisting(currentGross), NetIncomeMonthly.OrExisting(currentNet));
}
