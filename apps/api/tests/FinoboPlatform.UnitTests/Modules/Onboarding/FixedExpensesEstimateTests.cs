using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Onboarding;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Onboarding;

public sealed class FixedExpensesEstimateTests
{
    // A household income of 76 000 kr., split 50 000 and 26 000 where there are two adults.
    [Theory]
    [InlineData(1, 0, 76_000, null, 19_275)]
    [InlineData(1, 1, 76_000, null, 21_616)]
    [InlineData(1, 2, 76_000, null, 25_128)]
    [InlineData(1, 10, 76_000, null, 25_128)]
    [InlineData(2, 0, 50_000, 26_000, 22_148)]
    [InlineData(2, 1, 50_000, 26_000, 24_585)]
    [InlineData(2, 2, 50_000, 26_000, 24_733)]
    [InlineData(2, 3, 50_000, 26_000, 24_733)]
    public void Each_household_group_adds_its_share_of_the_salaries_to_its_base(
        int adults, int children, int firstAdult, int? secondAdult, int expected)
    {
        Assert.Equal(expected, FixedExpensesEstimate.Of(adults, children, Salary(firstAdult), Salary(secondAdult)));
    }

    [Theory]
    [InlineData(1, 0, 8_779)]
    [InlineData(1, 1, 6_462)]
    [InlineData(1, 2, 3_377)]
    [InlineData(2, 0, 14_312)]
    [InlineData(2, 1, 11_391)]
    [InlineData(2, 2, 11_973)]
    public void Without_salaries_the_estimate_is_the_base_alone(int adults, int children, int expected)
    {
        Assert.Equal(expected, FixedExpensesEstimate.Of(adults, children, firstAdultSalary: null, secondAdultSalary: null));
    }

    [Theory]
    [InlineData(40_000, null)]
    [InlineData(null, 40_000)]
    public void Two_adults_with_one_salary_get_the_share_of_that_salary(int? firstAdult, int? secondAdult)
    {
        // 14 312 + 0.1031 × 40 000.
        Assert.Equal(18_436m, FixedExpensesEstimate.Of(2, 0, Salary(firstAdult), Salary(secondAdult)));
    }

    [Fact]
    public void A_half_krone_rounds_up()
    {
        // 6 462 + 0.1994 × 22 500 = 10 948.5, where rounding half to even would give 10 948.
        Assert.Equal(10_949m, FixedExpensesEstimate.Of(1, 1, Salary(22_500), secondAdultSalary: null));
    }

    // 3 377 + 0.2862 × salary for one adult with two children: 999 999.24, 999 999.53 and 1 000 000.67.
    [Theory]
    [InlineData(3_482_258, 999_999)]
    [InlineData(3_482_259, 1_000_000)]
    [InlineData(3_482_263, 1_000_000)]
    public void The_estimate_stops_at_the_fixed_expenses_the_calculation_takes(int salary, int expected)
    {
        Assert.Equal(expected, FixedExpensesEstimate.Of(1, 2, Salary(salary), secondAdultSalary: null));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 0)]
    [InlineData(1, -1)]
    public void A_household_outside_the_groups_is_refused(int adults, int children)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FixedExpensesEstimate.Of(adults, children, Salary(76_000), null));
    }

    private static MonthlySalary? Salary(int? gross) => gross is { } kroner ? MonthlySalary.FromGross(kroner) : null;
}
