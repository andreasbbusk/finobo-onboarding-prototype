using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Calculator.Refinancing.Equity;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles.Interfaces;
using FinoboPlatform.Calculator.Refinancing.Selection;
using FinoboPlatform.Calculator.Refinancing.Selection.Interfaces;

namespace FinoboPlatform.Calculator.Refinancing.Profiles;

/// <summary>One new-loan profile worked out on the loans its plan moves, beside the loans that stay.</summary>
/// <param name="Plan">Which loans the profile moves, and why each other loan stays.</param>
/// <param name="Schedule">The new loan, on the shares of the loans the plan moves.</param>
/// <param name="StayingMonthlyPayment">What the loans that stay cost each month today, unrounded.</param>
/// <param name="MonthlySavings">Today's payments less the profile's monthly payment, never below zero, unrounded.</param>
/// <param name="DebtReduction">How far the new principal is below what the moved loans owe, never negative, unrounded.</param>
/// <param name="Equity">What the customer owns of the property once the plan is carried out.</param>
/// <param name="Loans">Each loan on its own in this profile, in the order the loans were given.</param>
public sealed record ProfileOutcome(
    RiskProfile Risk,
    LoanPlan Plan,
    PaymentSchedule Schedule,
    decimal StayingMonthlyPayment,
    decimal MonthlySavings,
    decimal DebtReduction,
    EquityPosition Equity,
    IReadOnlyList<LoanPosition> Loans)
{
    /// <summary>The new loan's principal, unrounded; 0 when the plan moves nothing.</summary>
    public decimal NewDebt => Schedule.Principal;

    /// <summary>The new loan's first monthly payment plus what the loans that stay cost today, unrounded.</summary>
    public decimal MonthlyPayment => Schedule.InitialMonthlyPayment + StayingMonthlyPayment;

    /// <summary>The profile's new loan on the loans its selection moves, set against today's payments.</summary>
    /// <exception cref="ArgumentException">
    /// Today's payments or the conversion do not hold one entry per loan, or the plan does not decide every loan.
    /// </exception>
    public static ProfileOutcome Of(ILoanProfile profile, ILoanSelection selection, ProfileBasis basis)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(basis);

        var loans = PricedLoans(profile, basis);
        var plan = PlanOf(selection, loans, basis.Property.LendingLimit);
        var moved = loans.Where((_, position) => plan.Moves(position)).ToList();
        var staying = loans.Where((_, position) => !plan.Moves(position)).ToList();
        var schedule = profile.Schedule(moved.Sum(loan => loan.NewDebtShare), basis.Market);
        var stayingMonthlyPayment = staying.Sum(loan => loan.Position.CurrentMonthlyPayment);

        return new ProfileOutcome(
            profile.Risk,
            plan,
            schedule,
            stayingMonthlyPayment,
            NonNegative.Difference(basis.Current.MonthlyPayment, schedule.InitialMonthlyPayment + stayingMonthlyPayment),
            NonNegative.Difference(moved.Sum(loan => loan.Loan.RemainingDebt), schedule.Principal),
            EquityPosition.Of(basis.Property, schedule.Principal, SecuredDebtOf(staying)),
            [.. loans.Select(loan => loan.Position)]);
    }

    // Each loan's share goes through the profile's own schedule, so a replaced profile prices the loans by its rule.
    // Payments are linear in the principal, so the shares' values and debts add up to the new loan's own.
    private static IReadOnlyList<PricedLoan> PricedLoans(ILoanProfile profile, ProfileBasis basis)
    {
        var loanDebts = basis.Conversion.LoanDebts;
        var payments = basis.Current.LoanMonthlyPayments;

        if (loanDebts.Count != basis.Loans.Count || payments.Count != basis.Loans.Count)
        {
            throw new ArgumentException("Today's payments and the conversion must hold one entry per loan.", nameof(basis));
        }

        return
        [
            .. basis.Loans.Select((loan, position) =>
            {
                var share = basis.Conversion.NewDebtFor(loanDebts[position]);

                return new PricedLoan(
                    loan,
                    share,
                    new LoanPosition(payments[position], profile.Schedule(share, basis.Market).InitialMonthlyPayment));
            }),
        ];
    }

    private static LoanPlan PlanOf(ILoanSelection selection, IReadOnlyList<PricedLoan> loans, decimal lendingLimit)
    {
        var plan = selection.Plan(loans, lendingLimit);

        return plan.Loans.Count == loans.Count
            ? plan
            : throw new ArgumentException("The selection must decide every loan.", nameof(selection));
    }

    private static decimal SecuredDebtOf(IEnumerable<PricedLoan> loans) =>
        loans.Where(loan => LoanCategoryFacts.IsSecuredOnProperty(loan.Loan)).Sum(loan => loan.Loan.RemainingDebt);
}
