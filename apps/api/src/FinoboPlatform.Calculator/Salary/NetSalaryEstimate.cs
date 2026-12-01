namespace FinoboPlatform.Calculator.Salary;

/// <summary>Each step of <see cref="NetSalary.Estimate"/>, in whole kroner a month.</summary>
internal sealed record NetSalaryEstimate(
    decimal Gross,
    decimal Net,
    decimal Atp,
    decimal LabourMarketContribution,
    decimal PersonalIncome,
    decimal EmploymentDeduction,
    decimal JobDeduction,
    decimal TaxableIncome,
    decimal PersonalAllowance,
    decimal BottomTax,
    decimal MunicipalTax,
    decimal MiddleTax,
    decimal TopTax,
    decimal TopTopTax);
