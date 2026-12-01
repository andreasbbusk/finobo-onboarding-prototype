using FinoboPlatform.Core.Modules.Dashboard;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Dashboard;

/// <summary>
/// The four figures as a pure function of their rows: the weighted rate, an absent source, and a
/// zero divisor.
/// </summary>
public sealed class DashboardStatisticsTests
{
    /// <summary>The seeded pair: a mortgage and a smaller, dearer bank loan.</summary>
    private static readonly Loan Mortgage = Owing(1_250_000m, 3.5m);

    private static readonly Loan BankLoan = Owing(300_000m, 6m);

    [Fact]
    public void Weights_the_interest_rate_by_debt_rather_than_averaging_the_rates()
    {
        var statistics = Of([Mortgage, BankLoan]);

        Assert.Equal(3.9838709677419354838709677419m, statistics.AverageInterestRate);
        Assert.NotEqual(4.75m, statistics.AverageInterestRate);
    }

    [Fact]
    public void Sums_the_debt_across_every_loan()
    {
        Assert.Equal(1_550_000m, Of([Mortgage, BankLoan]).TotalDebt);
    }

    [Fact]
    public void A_loan_with_no_recorded_debt_adds_nothing_to_the_total()
    {
        Assert.Equal(1_250_000m, Of([Mortgage, Owing(null, 6m)]).TotalDebt);
    }

    [Fact]
    public void A_rate_with_no_debt_behind_it_does_not_move_the_average()
    {
        Assert.Equal(3.5m, Of([Mortgage, Owing(null, 6m)]).AverageInterestRate);
    }

    [Fact]
    public void A_debt_with_no_recorded_rate_does_not_dilute_the_average()
    {
        Assert.Equal(3.5m, Of([Mortgage, Owing(250_000m, null)]).AverageInterestRate);
    }

    [Fact]
    public void No_rate_anywhere_is_null_rather_than_zero()
    {
        var statistics = Of([Owing(1_000_000m, null)]);

        Assert.Null(statistics.AverageInterestRate);
        Assert.Equal(1_000_000m, statistics.TotalDebt);
    }

    [Fact]
    public void No_loans_at_all_answers_null_debt_rather_than_zero()
    {
        var statistics = Of([]);

        Assert.Null(statistics.TotalDebt);
        Assert.Null(statistics.AverageInterestRate);
    }

    [Fact]
    public void Takes_the_newest_valuation_rather_than_the_last_one_in_the_list()
    {
        var statistics = Of(
            [],
            [Valuation(2026, 8, 3_100_000m), Valuation(2026, 6, 3_000_000m)]);

        Assert.Equal(3_100_000m, statistics.PropertyValue);
    }

    [Fact]
    public void Breaks_a_recorded_at_tie_by_valuation_id()
    {
        var recordedAt = new DateTime(2026, 8, 15, 9, 0, 0, DateTimeKind.Utc);
        var older = new PropertyValuation(Guid.Parse("10000000-0000-0000-0000-000000000000"), recordedAt, 3_000_000m, "user_input");
        var newer = new PropertyValuation(Guid.Parse("20000000-0000-0000-0000-000000000000"), recordedAt, 3_100_000m, "public_valuation");

        var statistics = Of([], [newer, older]);

        Assert.Equal(3_100_000m, statistics.PropertyValue);
    }

    [Fact]
    public void Divides_the_debt_by_the_newest_valuation()
    {
        var statistics = Of([Mortgage, BankLoan], [Valuation(2026, 6, 3_100_000m)]);

        Assert.Equal(0.5m, statistics.LoanToValue);
    }

    [Fact]
    public void No_valuation_answers_no_loan_to_value()
    {
        var statistics = Of([Mortgage], []);

        Assert.Null(statistics.PropertyValue);
        Assert.Null(statistics.LoanToValue);
        Assert.Equal(1_250_000m, statistics.TotalDebt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_valuation_that_is_not_positive_answers_no_loan_to_value(int value)
    {
        var statistics = Of([Mortgage], [Valuation(2026, 6, value)]);

        Assert.Equal(value, statistics.PropertyValue);
        Assert.Null(statistics.LoanToValue);
    }

    [Fact]
    public void A_negative_debt_answers_a_negative_loan_to_value()
    {
        // Pinned as the code behaves rather than as it should: only the divisor is guarded.
        // A negative remaining_debt is invalid data (no CHECK, no .nonnegative()), and a guard
        // here would hide the row behind a null.
        var statistics = Of([Owing(-250_000m, 10m)], [Valuation(2026, 6, 3_000_000m)]);

        Assert.Equal(-250_000m, statistics.TotalDebt);
        Assert.Equal(-0.0833333333333333333333333333m, statistics.LoanToValue);
    }

    [Fact]
    public void A_negative_debt_counts_toward_the_total_but_not_toward_the_rate()
    {
        var statistics = Of([Mortgage, Owing(-250_000m, 10m)]);

        Assert.Equal(1_000_000m, statistics.TotalDebt);
        Assert.Equal(3.5m, statistics.AverageInterestRate);
        Assert.NotEqual(1.875m, statistics.AverageInterestRate);
    }

    [Fact]
    public void No_debt_answers_no_loan_to_value()
    {
        var statistics = Of([], [Valuation(2026, 6, 3_100_000m)]);

        Assert.Equal(3_100_000m, statistics.PropertyValue);
        Assert.Null(statistics.LoanToValue);
    }

    [Fact]
    public void Nothing_recorded_answers_four_nulls()
    {
        Assert.Equal(new DashboardStatistics(null, null, null, null), DashboardStatistics.Of([], []));
    }

    /// <summary>A loan row with only the debt and the rate, the two columns a figure derives from.</summary>
    private static Loan Owing(decimal? debt, decimal? rate) =>
        ScriptedLoanRepository.Owing(Guid.NewGuid(), debt, rate);

    private static PropertyValuation Valuation(int year, int month, decimal value) =>
        new(Guid.NewGuid(), new DateTime(year, month, 15, 9, 0, 0, DateTimeKind.Utc), value, "avm");

    private static DashboardStatistics Of(
        IReadOnlyList<Loan> loans,
        IReadOnlyList<PropertyValuation>? valuations = null) =>
        DashboardStatistics.Of(loans, valuations ?? []);
}
