using FinoboPlatform.Calculator.Arithmetic;

namespace FinoboPlatform.Calculator.Salary;

// 2026 Danish salary tax at Copenhagen's municipal rate. When SKAT publishes the next year, replace these rates, the
// tax ceilings (skatteloft) and the locked payslip example in NetSalaryTests.
/// <summary>The take-home pay of a Danish monthly salary. See <c>docs/api/modules/onboarding.md</c>.</summary>
public static class NetSalary
{
    private const decimal MonthsPerYear = 12m;

    private const decimal AtpMonthly = 99m;

    private const decimal AtpFromGrossMonthly = 3_000m;

    private const decimal LabourMarketContributionRate = 0.08m;

    private const decimal PersonalAllowanceAnnual = 54_100m;

    private const decimal EmploymentDeductionRate = 0.1275m;

    private const decimal EmploymentDeductionAnnualCap = 63_300m;

    private const decimal JobDeductionRate = 0.045m;

    private const decimal JobDeductionMonthlyThreshold = 19_600m;

    private const decimal JobDeductionMonthlyCap = 258m;

    internal const decimal BottomTaxRate = 0.1201m;

    internal const decimal MunicipalTaxRate = 0.2339m;

    internal const decimal MiddleTaxRate = 0.075m;

    private const decimal MiddleTaxAnnualThreshold = 641_200m;

    internal const decimal TopTaxRate = 0.075m;

    private const decimal TopTaxAnnualThreshold = 777_900m;

    internal const decimal TopTopTaxRate = 0.05m;

    private const decimal TopTopTaxAnnualThreshold = 2_592_700m;

    /// <summary>The ceiling on bottom plus municipal tax.</summary>
    internal const decimal BottomCeilingRate = 0.4457m;

    /// <summary>The ceiling on bottom, municipal, middle and top tax.</summary>
    internal const decimal TopCeilingRate = 0.5207m;

    /// <summary>The ceiling on every bracket, top-top tax included.</summary>
    internal const decimal TopTopCeilingRate = 0.5707m;

    /// <summary>The net of a gross monthly salary, each step rounded to whole kroner as a payslip rounds it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The gross is negative or not whole kroner.</exception>
    public static decimal Monthly(decimal grossMonthly) => Estimate(grossMonthly).Net;

    /// <summary>The net of a gross monthly salary and every step on the way to it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The gross is negative or not whole kroner.</exception>
    internal static NetSalaryEstimate Estimate(decimal grossMonthly)
    {
        // A fixed message keeps the salary out of the exception, and so out of Sentry.
        if (grossMonthly < 0m || grossMonthly != decimal.Truncate(grossMonthly))
        {
            throw new ArgumentOutOfRangeException(nameof(grossMonthly), "The gross must be whole kroner, zero or more.");
        }

        var atp = grossMonthly < AtpFromGrossMonthly ? 0m : AtpMonthly;
        var contributionBase = grossMonthly - atp;
        var labourMarketContribution = Rounding.Nearest(contributionBase * LabourMarketContributionRate);
        var personalIncome = contributionBase - labourMarketContribution;
        var employmentDeduction = decimal.Min(
            Rounding.Nearest(contributionBase * EmploymentDeductionRate),
            Rounding.Nearest(EmploymentDeductionAnnualCap / MonthsPerYear));
        var jobDeduction = decimal.Min(
            Rounding.Nearest(NonNegative.Difference(grossMonthly, JobDeductionMonthlyThreshold) * JobDeductionRate),
            JobDeductionMonthlyCap);
        var taxableIncome = personalIncome - employmentDeduction - jobDeduction;
        var personalAllowance = Rounding.Nearest(PersonalAllowanceAnnual / MonthsPerYear);

        // With these rates every bracket stays under its tax ceiling, as NetSalaryTests checks, so no ceiling is applied.
        var bottomTax = TaxAbove(personalIncome - personalAllowance, BottomTaxRate);
        var municipalTax = TaxAbove(taxableIncome - personalAllowance, MunicipalTaxRate);
        var middleTax = AnnualBracketTax(personalIncome, MiddleTaxAnnualThreshold, MiddleTaxRate);
        var topTax = AnnualBracketTax(personalIncome, TopTaxAnnualThreshold, TopTaxRate);
        var topTopTax = AnnualBracketTax(personalIncome, TopTopTaxAnnualThreshold, TopTopTaxRate);
        var net = grossMonthly - atp - labourMarketContribution - bottomTax - municipalTax - middleTax - topTax - topTopTax;

        return new NetSalaryEstimate(
            grossMonthly, net, atp, labourMarketContribution, personalIncome, employmentDeduction, jobDeduction,
            taxableIncome, personalAllowance, bottomTax, municipalTax, middleTax, topTax, topTopTax);
    }

    private static decimal TaxAbove(decimal taxBase, decimal rate) =>
        taxBase <= 0m ? 0m : Rounding.Nearest(taxBase * rate);

    // The brackets are annual, so a month pays a twelfth of the tax on the year's income above the threshold.
    private static decimal AnnualBracketTax(decimal personalIncomeMonthly, decimal annualThreshold, decimal rate) =>
        Rounding.Nearest(NonNegative.Difference(personalIncomeMonthly * MonthsPerYear, annualThreshold) * rate / MonthsPerYear);
}
