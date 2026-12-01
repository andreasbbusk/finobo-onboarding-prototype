using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Core.Modules.Calculators.Refinancing.Interfaces;

/// <summary>Where a refinancing calculation's market rates and bond prices come from.</summary>
public interface IMarketAssumptionsSource
{
    /// <summary>The market a calculation made now should assume for the property and the debt on it.</summary>
    /// <param name="upliftedPropertyValue">The value in kroner, uplifted by zone if the customer entered it.</param>
    /// <param name="totalDebt">The principal owed across every loan, whichever of them move, in kroner.</param>
    Task<MarketAssumptions> CurrentAsync(
        decimal upliftedPropertyValue,
        decimal totalDebt,
        CancellationToken cancellationToken);
}
