using System.Collections.ObjectModel;
using FinoboPlatform.Calculator.Refinancing.Conversion.Interfaces;
using FinoboPlatform.Calculator.Refinancing.Current;
using FinoboPlatform.Calculator.Refinancing.Current.Interfaces;
using FinoboPlatform.Calculator.Refinancing.Equity;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.Calculator.Refinancing.Profiles.Interfaces;
using FinoboPlatform.Calculator.Refinancing.Selection.Interfaces;

namespace FinoboPlatform.Calculator.Refinancing;

/// <summary>One refinancing case with the strategies it was built with, ready to calculate.</summary>
public sealed class RefinancingCalculation
{
    /// <summary>The version of the product rules the default strategies implement.</summary>
    public const string RulesVersion = "1";

    private readonly PropertyInput _property;

    private readonly IReadOnlyList<ExistingLoan> _loans;

    private readonly MarketAssumptions _market;

    private readonly ZoneUplifts _zones;

    private readonly ICurrentPaymentModel _currentPaymentModel;

    private readonly IDebtConversion _debtConversion;

    private readonly IReadOnlyList<ILoanProfile> _profiles;

    private readonly ILoanSelection _loanSelection;

    // Only the builder calls this, after copying every list, so nothing it was given can change later.
    internal RefinancingCalculation(
        PropertyInput property,
        IReadOnlyList<ExistingLoan> loans,
        MarketAssumptions market,
        ZoneUplifts zones,
        ICurrentPaymentModel currentPaymentModel,
        IDebtConversion debtConversion,
        IReadOnlyList<ILoanProfile> profiles,
        ILoanSelection loanSelection)
    {
        _property = property;
        _loans = loans;
        _market = market;
        _zones = zones;
        _currentPaymentModel = currentPaymentModel;
        _debtConversion = debtConversion;
        _profiles = profiles;
        _loanSelection = loanSelection;
        Composition = new RefinancingComposition(RulesVersion, Steps());
    }

    /// <summary>The rules version and every step's strategy, in the order the steps run.</summary>
    public RefinancingComposition Composition { get; }

    /// <summary>Runs the base steps in their fixed order and returns every figure they produce.</summary>
    public RefinancingResult Calculate()
    {
        var current = CurrentPosition.Of(_loans, _currentPaymentModel);
        var conversion = _debtConversion.Convert(_loans, _market);
        var property = PropertyPosition.Of(_property, _zones, _market);
        var basis = new ProfileBasis(_loans, current, conversion, property, _market);
        IReadOnlyList<ProfileOutcome> profiles =
            [.. _profiles.Select(profile => ProfileOutcome.Of(profile, _loanSelection, basis))];

        return new RefinancingResult(Composition, _market, _zones, current, conversion, property, profiles, []);
    }

    // Every result shares this list, so it is handed out as a view that cannot be cast back and changed.
    // The selection is listed last because it chooses on each profile's own prices.
    private ReadOnlyCollection<CompositionStep> Steps()
    {
        List<CompositionStep> steps =
        [
            CompositionStep.Of(CompositionStep.CurrentPayment, _currentPaymentModel),
            CompositionStep.Of(CompositionStep.DebtConversion, _debtConversion),
            .. _profiles.Select(profile => CompositionStep.Of(CompositionStep.Profile(profile.Risk), profile)),
            CompositionStep.Of(CompositionStep.LoanSelection, _loanSelection),
        ];

        return steps.AsReadOnly();
    }
}
