using FinoboPlatform.Calculator.Refinancing.Conversion;
using FinoboPlatform.Calculator.Refinancing.Conversion.Interfaces;
using FinoboPlatform.Calculator.Refinancing.Current;
using FinoboPlatform.Calculator.Refinancing.Current.Interfaces;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.Calculator.Refinancing.Profiles.Interfaces;
using FinoboPlatform.Calculator.Refinancing.Selection;
using FinoboPlatform.Calculator.Refinancing.Selection.Interfaces;

namespace FinoboPlatform.Calculator.Refinancing;

/// <summary>Assembles a refinancing calculation: the required base, then optional steps and rule overrides.</summary>
public sealed class RefinancingCalculationBuilder
{
    private readonly PropertyInput _property;

    private readonly IReadOnlyList<ExistingLoan> _loans;

    private readonly MarketAssumptions _market;

    private readonly ZoneUplifts _zones;

    private readonly ICurrentPaymentModel _currentPaymentModel = new ScheduledPayment();

    // Keyed by risk, which identifies a profile, so the result lists the profiles in RiskProfile order.
    private readonly SortedDictionary<RiskProfile, ILoanProfile> _profiles = new()
    {
        [RiskProfile.High] = new InterestOnlyBenchmarkProfile(),
    };

    private readonly HashSet<string> _setSlots = [];

    private readonly List<string> _repeatedSlots = [];

    private IDebtConversion _debtConversion = new BondBuybackConsolidation();

    private ILoanSelection _loanSelection = new LargestSavingWithinLendingLimit();

    /// <summary>A builder for the case every calculation needs: the property, its loans, the market and the zones.</summary>
    /// <exception cref="ArgumentException">
    /// There are no loans, more than <see cref="LargestSavingWithinLendingLimit.MaxLoans"/>, or a null one.
    /// </exception>
    public RefinancingCalculationBuilder(
        PropertyInput property,
        IReadOnlyList<ExistingLoan> loans,
        MarketAssumptions market,
        ZoneUplifts zones)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(loans);
        ArgumentNullException.ThrowIfNull(market);
        ArgumentNullException.ThrowIfNull(zones);

        if (loans.Count == 0)
        {
            throw new ArgumentException("A calculation needs at least one loan.", nameof(loans));
        }

        // The cap is the default selection's, so a case it could not plan is refused before a rule is chosen.
        if (loans.Count > LargestSavingWithinLendingLimit.MaxLoans)
        {
            throw new ArgumentException(
                $"A calculation takes at most {LargestSavingWithinLendingLimit.MaxLoans} loans.",
                nameof(loans));
        }

        if (loans.Any(loan => loan is null))
        {
            throw new ArgumentException("A loan is null.", nameof(loans));
        }

        _property = property;
        _loans = [.. loans];
        _market = market;
        _zones = zones;
    }

    /// <summary>Buys back each priced loan at its real price; a loan with no price keeps the table.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A price is given for a position with no loan.</exception>
    public RefinancingCalculationBuilder WithBondPrices(BondPrices bondPrices)
    {
        ArgumentNullException.ThrowIfNull(bondPrices);

        var lastPricedPosition = bondPrices.PricesByLoanPosition.Keys.DefaultIfEmpty(-1).Max();

        // A price meant for a loan that is not there points at prices and loans that do not belong together.
        if (lastPricedPosition >= _loans.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(bondPrices),
                lastPricedPosition,
                $"A price is given for loan position {lastPricedPosition}, but there are {_loans.Count} loans.");
        }

        Claim(CompositionStep.DebtConversion);
        _debtConversion = new BondPriceConversion(bondPrices, _debtConversion);

        return this;
    }

    /// <summary>Adds the profile, or replaces the one with the same risk.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The profile's risk names no <see cref="RiskProfile"/>.</exception>
    public RefinancingCalculationBuilder WithProfile(ILoanProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var risk = DefinedValue.Checked(profile.Risk);

        Claim(CompositionStep.Profile(risk));
        _profiles[risk] = profile;

        return this;
    }

    /// <summary>Replaces the rule that decides which loans each profile moves.</summary>
    public RefinancingCalculationBuilder WithLoanSelection(ILoanSelection loanSelection)
    {
        ArgumentNullException.ThrowIfNull(loanSelection);

        Claim(CompositionStep.LoanSelection);
        _loanSelection = loanSelection;

        return this;
    }

    /// <summary>The calculation as built so far; later calls to this builder do not change it.</summary>
    /// <exception cref="InvalidOperationException">A step's strategy was set more than once.</exception>
    public RefinancingCalculation Build()
    {
        // Two recipes replacing one rule, such as two A/B tests, would otherwise overlap unnoticed.
        if (_repeatedSlots.Count > 0)
        {
            throw new InvalidOperationException(
                $"Each of these steps was set more than once: {string.Join(", ", _repeatedSlots)}.");
        }

        return new RefinancingCalculation(
            _property,
            _loans,
            _market,
            _zones,
            _currentPaymentModel,
            _debtConversion,
            [.. _profiles.Values],
            _loanSelection);
    }

    private void Claim(string slot)
    {
        if (!_setSlots.Add(slot))
        {
            _repeatedSlots.Add(slot);
        }
    }
}
