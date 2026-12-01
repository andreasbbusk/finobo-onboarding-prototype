using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

/// <summary>A loan on the home: <c>realkredit</c> or <c>banklaan</c>.</summary>
public abstract class HomeLoanInput : LoanInput
{
    /// <summary>Whole years left on the loan. 50 leaves headroom above the 30 a Danish mortgage runs.</summary>
    [JsonPropertyName("remainingTermYears")]
    [Range(ExistingLoan.ShortestTermYears, ExistingLoan.LongestTermYears)]
    public required int RemainingTermYears { get; set; }

    /// <summary><c>fast</c> or <c>variabel</c>.</summary>
    [JsonPropertyName("rateType")]
    [Required]
    [AllowedValues(LoanRateTypes.Fixed, LoanRateTypes.Variable)]
    public required string RateType { get; set; }

    /// <summary><c>afdrag</c> (amortising) or <c>afdragsfri</c> (interest-only).</summary>
    [JsonPropertyName("repayment")]
    [Required]
    [AllowedValues(LoanRepayments.Amortising, LoanRepayments.InterestOnly)]
    public required string Repayment { get; set; }

    /// <summary>Whatever the caller typed about the loan, at most 2,000 characters. May be omitted.</summary>
    [JsonPropertyName("note")]
    [MaxLength(LeadFieldLengths.LoanNote)]
    public string Note { get; set; } = null!;

    private protected override OnboardingLoan ToLoan(Guid id) =>
        base.ToLoan(id) with
        {
            RemainingTermYears = RemainingTermYears,
            RateType = RateType,
            Repayment = Repayment,
            Note = Note,
        };
}
