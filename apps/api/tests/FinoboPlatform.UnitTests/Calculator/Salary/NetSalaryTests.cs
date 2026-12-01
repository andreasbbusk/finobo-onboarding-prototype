using FinoboPlatform.Calculator.Salary;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Salary;

public sealed class NetSalaryTests
{
    [Fact]
    public void The_35000_kr_payslip_example_matches_at_every_step() =>
        Assert.Equal(
            new NetSalaryEstimate(
                Gross: 35_000m,
                Net: 23_439m,
                Atp: 99m,
                LabourMarketContribution: 2_792m,
                PersonalIncome: 32_109m,
                EmploymentDeduction: 4_450m,
                JobDeduction: 258m,
                TaxableIncome: 27_401m,
                PersonalAllowance: 4_508m,
                BottomTax: 3_315m,
                MunicipalTax: 5_355m,
                MiddleTax: 0m,
                TopTax: 0m,
                TopTopTax: 0m),
            NetSalary.Estimate(35_000m));

    [Theory]
    [InlineData(35_000, 23_439)]
    [InlineData(2_999, 2_759)]
    [InlineData(3_000, 2_669)]
    [InlineData(19_600, 13_767)]
    [InlineData(80_000, 48_220)]
    [InlineData(250_000, 125_101)]
    [InlineData(0, 0)]
    // The employment deduction lands on 994.5, which rounds up to 995; rounding to even would give 6,464.
    [InlineData(7_899, 6_465)]
    public void Gross_gives_the_locked_net(int grossMonthly, int netMonthly) =>
        Assert.Equal(netMonthly, NetSalary.Monthly(grossMonthly));

    [Theory]
    [InlineData(35_000)]
    [InlineData(2_999)]
    [InlineData(3_000)]
    [InlineData(19_600)]
    [InlineData(80_000)]
    [InlineData(250_000)]
    [InlineData(0)]
    public void Net_is_the_gross_less_atp_and_every_tax(int grossMonthly)
    {
        var estimate = NetSalary.Estimate(grossMonthly);

        Assert.Equal(
            estimate.Gross - estimate.Atp - estimate.LabourMarketContribution - estimate.BottomTax - estimate.MunicipalTax
                - estimate.MiddleTax - estimate.TopTax - estimate.TopTopTax,
            estimate.Net);
    }

    [Theory]
    [InlineData(2_999, 0)]
    [InlineData(3_000, 99)]
    public void Atp_starts_at_a_gross_of_3000_kr(int grossMonthly, int atp) =>
        Assert.Equal(atp, NetSalary.Estimate(grossMonthly).Atp);

    [Fact]
    public void A_gross_of_19600_kr_has_no_job_deduction() =>
        Assert.Equal(0m, NetSalary.Estimate(19_600m).JobDeduction);

    [Theory]
    [InlineData(80_000, true, true, false)]
    [InlineData(250_000, true, true, true)]
    public void Each_bracket_taxes_only_above_its_threshold(int grossMonthly, bool middle, bool top, bool topTop)
    {
        var estimate = NetSalary.Estimate(grossMonthly);

        Assert.Equal((middle, top, topTop), (estimate.MiddleTax > 0m, estimate.TopTax > 0m, estimate.TopTopTax > 0m));
    }

    [Theory]
    [InlineData(-1d)]
    [InlineData(35_000.5d)]
    public void Refuses_a_gross_that_is_negative_or_not_whole_kroner(double grossMonthly) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => NetSalary.Monthly((decimal)grossMonthly));

    // No ceiling is applied in the estimate, which holds only while every rate sum stays under its ceiling.
    [Fact]
    public void Copenhagens_rates_stay_under_each_tax_ceiling()
    {
        const decimal bottomAndMunicipal = NetSalary.BottomTaxRate + NetSalary.MunicipalTaxRate;
        const decimal withMiddleAndTop = bottomAndMunicipal + NetSalary.MiddleTaxRate + NetSalary.TopTaxRate;
        const decimal withTopTop = withMiddleAndTop + NetSalary.TopTopTaxRate;

        Assert.InRange(bottomAndMunicipal, 0m, NetSalary.BottomCeilingRate);
        Assert.InRange(withMiddleAndTop, 0m, NetSalary.TopCeilingRate);
        Assert.InRange(withTopTop, 0m, NetSalary.TopTopCeilingRate);
    }
}
