using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Core.Modules.Calculators.Refinancing;

/// <summary>Stated loans as the engine takes them, with the defaults that filled their gaps.</summary>
/// <param name="Loans">One loan per stated loan, in the order they were stated.</param>
/// <param name="AppliedDefaults">Every default put in place of a missing or unknown field; empty when none was.</param>
public sealed record ExistingLoans(IReadOnlyList<ExistingLoan> Loans, IReadOnlyList<AppliedDefault> AppliedDefaults)
{
    // A spelling no table lists defaults too; only a stored category can hold one, as its column has no CHECK.
    private const LoanCategory DefaultCategory = LoanCategory.BankLoan;

    private const RateType DefaultRateType = RateType.Variable;

    private const Repayment DefaultRepayment = Repayment.Amortising;

    private const int DefaultTermYears = 25;

    private const decimal DefaultDebt = 0m;

    /// <summary>Maps each stated loan, giving a missing or unknown kind, term or debt its default.</summary>
    /// <exception cref="ArgumentException">A loan states no rate, which no default can stand in for.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A stated rate, term or debt the engine refuses.</exception>
    public static ExistingLoans From(IReadOnlyList<StatedLoan> stated)
    {
        ArgumentNullException.ThrowIfNull(stated);

        var loans = new List<ExistingLoan>(stated.Count);
        var applied = new List<AppliedDefault>();

        for (var position = 0; position < stated.Count; position++)
        {
            var loan = stated[position];
            var ratePercent = loan.RatePercent ?? throw new ArgumentException("A stated loan has no rate.", nameof(stated));

            loans.Add(ToExistingLoan(loan, ratePercent, new LoanDefaults(position, applied)));
        }

        return new ExistingLoans(loans, applied);
    }

    private static ExistingLoan ToExistingLoan(StatedLoan loan, decimal ratePercent, LoanDefaults defaults)
    {
        var category = defaults.Spelled(LoanField.Category, loan.Category, LoanSpellings.Categories, DefaultCategory);

        // A kind whose loans have no rate type or repayment of their own records no gap for them.
        var (rateType, repayment) = LoanCategoryFacts.RateTermsOf(category)
            ?? (defaults.Spelled(LoanField.RateType, loan.RateType, LoanSpellings.RateTypes, DefaultRateType),
                defaults.Spelled(LoanField.Repayment, loan.Repayment, LoanSpellings.Repayments, DefaultRepayment));
        var termYears = TermYears(loan, defaults);
        var debt = defaults.Stated(LoanField.RemainingDebt, loan.RemainingDebt, DefaultDebt);

        return new ExistingLoan(category, rateType, repayment, ratePercent, termYears, debt, loan.MonthlyPayment);
    }

    // A stated payment prices the loan, so it takes no term and records no gap for one.
    private static int? TermYears(StatedLoan loan, LoanDefaults defaults) =>
        loan.MonthlyPayment is null
            ? defaults.Stated(LoanField.RemainingTermYears, StatedTerm(loan.RemainingTermYears), DefaultTermYears)
            : null;

    // A stated term of 0 counts as no term rather than a refusal, so such a loan still calculates.
    private static int? StatedTerm(int? years) => years is 0 ? null : years;

    /// <summary>Fills the gaps of the loan at <paramref name="position"/>, recording each default in <paramref name="applied"/>.</summary>
    private sealed class LoanDefaults(int position, List<AppliedDefault> applied)
    {
        /// <summary>The stated value, or the fallback, recorded as missing.</summary>
        internal T Stated<T>(LoanField field, T? value, T fallback)
            where T : struct =>
            value ?? Defaulted(field, DefaultCause.Missing, fallback);

        /// <summary>The value a spelling names, or the fallback, recorded as missing or unrecognised.</summary>
        internal T Spelled<T>(LoanField field, string? spelling, IReadOnlyDictionary<string, T> spellings, T fallback) =>
            spelling is null ? Defaulted(field, DefaultCause.Missing, fallback)
            : spellings.TryGetValue(spelling, out var value) ? value
            : Defaulted(field, DefaultCause.Unrecognised, fallback);

        private T Defaulted<T>(LoanField field, DefaultCause cause, T value)
        {
            applied.Add(new AppliedDefault(position, field, cause));

            return value;
        }
    }
}
