using FinoboPlatform.Calculator.Refinancing.Profiles;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Profiles;

public sealed class PaymentScheduleTests
{
    [Fact]
    public void An_annuity_repays_from_the_first_month_with_no_interest_only_years() =>
        Assert.Equal(new PaymentSchedule(2_450_000m, 4m, 30, 0), PaymentSchedule.Annuity(2_450_000m, 4m, 30));

    [Fact]
    public void Pays_only_interest_at_first_so_2_450_000_at_4_percent_pays_98_000_over_12_a_month() =>
        Assert.Equal(98_000m / 12m, new PaymentSchedule(2_450_000m, 4m, 30, 10).InterestOnlyMonthlyPayment);

    [Fact]
    public void Then_repays_the_whole_principal_over_the_years_left_so_1_200_000_at_0_percent_pays_5000_a_month_from_year_11()
    {
        var schedule = new PaymentSchedule(1_200_000m, 0m, 30, 10);

        Assert.Equal((0m, 5_000m), (schedule.InterestOnlyMonthlyPayment, schedule.AmortisingMonthlyPayment));
    }

    [Fact]
    public void Repays_over_at_least_one_year_when_the_interest_only_years_fill_the_term_so_1_200_000_at_0_percent_pays_100_000() =>
        Assert.Equal(100_000m, new PaymentSchedule(1_200_000m, 0m, 10, 10).AmortisingMonthlyPayment);

    [Fact]
    public void Starts_with_the_interest_only_payment_when_it_has_interest_only_years_and_with_the_annuity_otherwise()
    {
        var interestOnlyFirst = new PaymentSchedule(1_200_000m, 6m, 30, 10);
        var annuityFromTheStart = PaymentSchedule.Annuity(3_600_000m, 0m, 30);

        Assert.Equal(
            (6_000m, 10_000m),
            (interestOnlyFirst.InitialMonthlyPayment, annuityFromTheStart.InitialMonthlyPayment));
    }
}
