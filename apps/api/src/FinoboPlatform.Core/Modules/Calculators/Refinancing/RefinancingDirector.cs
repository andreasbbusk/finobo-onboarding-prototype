using System.Collections.Frozen;
using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Selection;
using FinoboPlatform.Core.Modules.Calculators.Refinancing.Interfaces;

namespace FinoboPlatform.Core.Modules.Calculators.Refinancing;

/// <summary>The recipe for a refinancing request: map it at the edge, fetch the market, build and calculate.</summary>
public sealed class RefinancingDirector(IMarketAssumptionsSource market, ZoneUplifts zones) : IRefinancingDirector
{
    // The engine owns every range and names the field it refuses, so no range is copied here.
    private static readonly FrozenDictionary<string, NotCalculableReason> RefusedFields =
        new Dictionary<string, NotCalculableReason>
        {
            [nameof(PropertyInput.Value)] = NotCalculableReason.PropertyValueOutOfRange,
            [nameof(PropertyInput.ValueSource)] = NotCalculableReason.ValueSourceUndefined,
            [nameof(PropertyInput.Postcode)] = NotCalculableReason.PostcodeOutOfRange,
            [nameof(ExistingLoan.RatePercent)] = NotCalculableReason.LoanRateOutOfRange,
            [nameof(ExistingLoan.RemainingTermYears)] = NotCalculableReason.LoanTermOutOfRange,
            [nameof(ExistingLoan.RemainingDebt)] = NotCalculableReason.LoanDebtOutOfRange,
        }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <inheritdoc/>
    public async Task<RefinancingOutcome> CalculateAsync(
        RefinancingRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // A null property or loan is the caller's defect rather than base data that cannot be calculated.
        if (request.Property is null || request.Loans is null || request.Loans.Any(loan => loan is null))
        {
            throw new ArgumentNullException(nameof(request), "The request's property or loans, or one of its loans, are null.");
        }

        return await (request switch
        {
            { Property.Valuation: null } => Refused(NotCalculableReason.NoPropertyValue),
            { Property.Postcode: null } => Refused(NotCalculableReason.NoPostcode),
            { Loans.Count: 0 } => Refused(NotCalculableReason.NoLoans),
            { Loans.Count: > LargestSavingWithinLendingLimit.MaxLoans } => Refused(NotCalculableReason.TooManyLoans),

            // No default rate gives a payment worth showing, so a loan without one is missing base data.
            { Loans: var loans } when loans.Any(loan => loan.RatePercent is null) =>
                Refused(NotCalculableReason.LoanRateMissing),
            { Property: { Valuation: { } valuation, Postcode: { } postcode } } =>
                BuildAndCalculateAsync(request, valuation, postcode, cancellationToken),
        });
    }

    private static Task<RefinancingOutcome> Refused(NotCalculableReason reason) =>
        Task.FromResult<RefinancingOutcome>(new RefinancingOutcome.NotCalculable(reason));

    /// <summary>Builds the engine's inputs from a request whose base is all there, and calculates them.</summary>
    private async Task<RefinancingOutcome> BuildAndCalculateAsync(
        RefinancingRequest request,
        CalculatorValuation valuation,
        int postcode,
        CancellationToken cancellationToken)
    {
        PropertyInput property;
        ExistingLoans loans;

        try
        {
            property = new PropertyInput(valuation.Value, valuation.Source, postcode);
            loans = ExistingLoans.From(request.Loans);
        }
        catch (ArgumentOutOfRangeException refusal) when (ReasonFor(refusal) is { } reason)
        {
            return new RefinancingOutcome.NotCalculable(reason);
        }

        var assumptions = await market.CurrentAsync(
            zones.UpliftedValue(property),
            ExistingLoan.TotalDebt(loans.Loans),
            cancellationToken);
        var result = new RefinancingCalculationBuilder(property, loans.Loans, assumptions, zones).Build().Calculate();

        return new RefinancingOutcome.Calculated(property, loans.Loans, loans.AppliedDefaults, result);
    }

    // A refusal of a field this table does not name is a defect, so it propagates rather than reading as bad input.
    private static NotCalculableReason? ReasonFor(ArgumentOutOfRangeException refusal) =>
        refusal.ParamName is { } field && RefusedFields.TryGetValue(field, out var reason) ? reason : null;
}
