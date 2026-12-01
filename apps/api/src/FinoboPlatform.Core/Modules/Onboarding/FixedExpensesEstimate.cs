using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Core.Modules.Household;

namespace FinoboPlatform.Core.Modules.Onboarding;

/// <summary>What a household typically spends on fixed bills a month. See <c>docs/api/modules/onboarding.md</c>.</summary>
public static class FixedExpensesEstimate
{
    /// <summary>
    /// The household's base amount plus its share of the adults' salaries, in whole kroner, at most
    /// <see cref="HouseholdFieldRules.MaxFixedMonthlyExpensesDkk"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The household is not 1 or 2 adults with 0 or more children.</exception>
    public static decimal Of(int adults, int children, MonthlySalary? firstAdultSalary, MonthlySalary? secondAdultSalary)
    {
        var (baseAmount, incomeShare) = Coefficients(adults, children);
        var income = (firstAdultSalary?.Gross ?? 0m) + (secondAdultSalary?.Gross ?? 0m);
        var estimate = DisplayRounding.Nearest(baseAmount + (incomeShare * income));

        // The calculation step refuses more, and the estimate prefills what the customer sends it.
        return Math.Min(estimate, HouseholdFieldRules.MaxFixedMonthlyExpensesDkk);
    }

    private static (decimal BaseAmount, decimal IncomeShare) Coefficients(int adults, int children) =>
        (adults, children) switch
        {
            (1, 0) => (8_779m, 0.1381m),
            (1, 1) => (6_462m, 0.1994m),
            (1, >= 2) => (3_377m, 0.2862m),
            (2, 0) => (14_312m, 0.1031m),
            (2, 1) => (11_391m, 0.1736m),
            (2, >= 2) => (11_973m, 0.1679m),
            _ when adults is < 1 or > 2 => throw new ArgumentOutOfRangeException(nameof(adults), adults, "Adults must be 1 or 2."),
            _ => throw new ArgumentOutOfRangeException(nameof(children), children, "Children must not be negative."),
        };
}
