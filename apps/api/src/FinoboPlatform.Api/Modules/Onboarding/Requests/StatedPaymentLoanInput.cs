using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

/// <summary>A loan that states its monthly payment instead of a term: <c>car</c>, <c>consumer</c>, <c>student</c> or <c>family</c>.</summary>
public abstract class StatedPaymentLoanInput : LoanInput
{
    /// <summary>What the loan costs each month today, in kroner, and what the calculation prices it at; 0 for a loan not being paid off.</summary>
    [JsonPropertyName("monthlyPayment")]
    [Range(0, DanishKroner.MaximumAmountBound)]
    public required decimal MonthlyPayment { get; set; }

    private protected override OnboardingLoan ToLoan(Guid id) =>
        base.ToLoan(id) with
        {
            RemainingTermYears = Annuity.YearsToRepay(RemainingDebt, InterestRate, MonthlyPayment),
            MonthlyPayment = MonthlyPayment,
        };
}
