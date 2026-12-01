using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using FinoboPlatform.UnitTests.Support.Doubles;

namespace FinoboPlatform.UnitTests.Support.Examples;

/// <summary>One of the approved spec's worked examples: its property, its loans and the figures it shows.</summary>
internal sealed record SpecExample(
    string Name,
    PropertyInput Property,
    IReadOnlyList<ExistingLoan> Loans,
    RefinancingFigures Figures)
{
    /// <summary>A fixed mortgage, an interest-only variable mortgage and a bank loan: 2,450,000 in Odense's 5000.</summary>
    internal static SpecExample One { get; } = new(
        "example 1",
        new(4_000_000m, ValueSource.PublicValuation, 5000),
        [
            new(LoanCategory.Mortgage, RateType.Fixed, Repayment.Amortising, 5m, 25, 1_800_000m),
            new(LoanCategory.Mortgage, RateType.Variable, Repayment.InterestOnly, 4.2m, 20, 400_000m),
            new(LoanCategory.BankLoan, RateType.Variable, Repayment.Amortising, 7.5m, 10, 250_000m),
        ],
        SpecExampleFigures.One);

    /// <summary>A fixed mortgage of 1,500,000 at 2 % on an AVM in 6800, off the major-city list.</summary>
    internal static SpecExample Two { get; } = new(
        "example 2",
        new(2_500_000m, ValueSource.Avm, 6800),
        [new(LoanCategory.Mortgage, RateType.Fixed, Repayment.Amortising, 2m, 20, 1_500_000m)],
        SpecExampleFigures.Two);

    /// <summary>An interest-only bank loan of 600,000 at 3 % on a public valuation in 7100, off the list.</summary>
    internal static SpecExample Three { get; } = new(
        "example 3",
        new(1_800_000m, ValueSource.PublicValuation, 7100),
        [new(LoanCategory.BankLoan, RateType.Variable, Repayment.InterestOnly, 3m, 15, 600_000m)],
        SpecExampleFigures.Three);

    /// <summary>Example 1's loan counts, all three loans moving into one; the spec states no counts.</summary>
    internal static LoanCounts OneLoanCounts { get; } = new(Current: 3, New: 1);

    /// <summary>The three examples, in the spec's order.</summary>
    internal static IReadOnlyList<SpecExample> All { get; } = [One, Two, Three];

    /// <summary>The spec's market: a 4 % benchmark and every bond at par.</summary>
    internal static MarketAssumptions Market { get; } = TestMarkets.At(4m);

    /// <summary>The example with this name.</summary>
    internal static SpecExample Named(string name) => All.Single(example => example.Name == name);

    /// <summary>A builder over the example with no optional step, in the spec's market and zones.</summary>
    internal RefinancingCalculationBuilder Builder() => new(Property, Loans, Market, TestZones.Approved);

    /// <summary>The example as a caller states it: the property's value and source, and each loan in its spellings.</summary>
    internal RefinancingRequest Request() =>
        new(
            new CalculatorProperty(new CalculatorValuation(Property.Value, Property.ValueSource), Property.Postcode),
            [.. Loans.Select(Stated)]);

    private static StatedLoan Stated(ExistingLoan loan) =>
        new()
        {
            Category = SpellingOf(LoanSpellings.Categories, loan.LoanCategory),
            RateType = SpellingOf(LoanSpellings.RateTypes, loan.RateType),
            Repayment = SpellingOf(LoanSpellings.Repayments, loan.Repayment),
            RatePercent = loan.RatePercent,
            RemainingTermYears = loan.RemainingTermYears,
            RemainingDebt = loan.RemainingDebt,
            MonthlyPayment = loan.MonthlyPayment,
        };

    private static string SpellingOf<T>(IReadOnlyDictionary<string, T> spellings, T value)
        where T : struct, Enum =>
        spellings.Single(spelling => spelling.Value.Equals(value)).Key;
}
