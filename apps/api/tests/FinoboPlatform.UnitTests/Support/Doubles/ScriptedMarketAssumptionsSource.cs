using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Core.Modules.Calculators.Refinancing.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Serves one market and records how often, and about what, it was asked.</summary>
internal sealed class ScriptedMarketAssumptionsSource(MarketAssumptions market) : IMarketAssumptionsSource
{
    /// <summary>How many times a calculation asked for the market.</summary>
    internal int Calls { get; private set; }

    /// <summary>The uplifted property value and total debt of the latest call; null before the first.</summary>
    internal (decimal UpliftedPropertyValue, decimal TotalDebt)? Asked { get; private set; }

    /// <summary>Set to make the read fail instead of answering.</summary>
    internal Exception? Failure { get; set; }

    /// <inheritdoc/>
    public Task<MarketAssumptions> CurrentAsync(
        decimal upliftedPropertyValue,
        decimal totalDebt,
        CancellationToken cancellationToken)
    {
        Calls++;
        Asked = (upliftedPropertyValue, totalDebt);

        return Failure is { } failure ? Task.FromException<MarketAssumptions>(failure) : Task.FromResult(market);
    }
}
