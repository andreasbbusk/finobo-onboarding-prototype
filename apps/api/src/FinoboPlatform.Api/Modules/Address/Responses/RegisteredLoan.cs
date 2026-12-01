using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Loans;
using CoreEnrichment = FinoboPlatform.Core.Modules.Address.Enrichment;

namespace FinoboPlatform.Api.Modules.Address.Responses;

/// <summary>A mortgage or bank loan registered against the property, to prefill a loan with.</summary>
public sealed record RegisteredLoan
{
    /// <summary><c>realkredit</c> or <c>banklaan</c>, as a loan in the create-account body takes it.</summary>
    [JsonPropertyName("category")]
    [AllowedValues(LoanCategories.Mortgage, LoanCategories.BankLoan)]
    public required string Category { get; init; }

    // Limited as a loan input's remainingDebt, which a client prefills with it.
    /// <summary>Outstanding principal in kroner, an estimate by Råd til Bolig.</summary>
    [JsonPropertyName("remainingDebt")]
    [OpenApi.Document.MaxDecimals(DanishKroner.Decimals)]
    public required decimal RemainingDebt { get; init; }

    // Limited as a loan input's interestRate, which a client prefills with it.
    /// <summary>Annual rate in percent to two decimals, interest plus contribution, an estimate by Råd til Bolig. Null where unknown.</summary>
    [JsonPropertyName("interestRate")]
    [OpenApi.Document.MaxDecimals(InterestRates.Decimals)]
    public required decimal? InterestRate { get; init; }

    /// <summary>Whole years left, an estimate by Råd til Bolig. Null where unknown.</summary>
    [JsonPropertyName("remainingTermYears")]
    [Range(
        CoreEnrichment.EnrichedPropertyRules.RegisteredLoanTermYearsMinimum,
        CoreEnrichment.EnrichedPropertyRules.RegisteredLoanTermYearsMaximum)]
    public required int? RemainingTermYears { get; init; }

    // Absent rather than null where unknown, as LoanInput on POST /onboarding/calculate takes the two enums.
    /// <summary><c>fast</c> for a fixed-rate loan and <c>variabel</c> for any other, absent where Råd til Bolig named no variant.</summary>
    [JsonPropertyName("rateType")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [OpenApi.Document.OptionalAllowedValues(LoanRateTypes.Fixed, LoanRateTypes.Variable)]
    public string RateType { get; init; } = null!;

    /// <summary><c>F_KORT</c> on a CITA6 loan, and absent on any other.</summary>
    [JsonPropertyName("variableSubtype")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [OpenApi.Document.OptionalAllowedValues(LoanVariableSubtypes.FKort)]
    public string VariableSubtype { get; init; } = null!;

    /// <summary>Next refinancing as a calendar date. Null where unknown.</summary>
    [JsonPropertyName("refinancingDate")]
    public required DateOnly? RefinancingDate { get; init; }

    /// <summary>The lender's name as Råd til Bolig spells it, for display only. Null where unknown.</summary>
    [JsonPropertyName("lender")]
    public required string? Lender { get; init; }

    /// <summary>The published shape of a core registered loan.</summary>
    internal static RegisteredLoan From(CoreEnrichment.RegisteredLoan loan)
    {
        ArgumentNullException.ThrowIfNull(loan);

        return new RegisteredLoan
        {
            Category = loan.Category,
            RemainingDebt = loan.RemainingDebt,
            InterestRate = loan.InterestRate,
            RemainingTermYears = loan.RemainingTermYears,
            RateType = loan.RateType!,
            VariableSubtype = loan.VariableSubtype!,
            RefinancingDate = loan.RefinancingDate,
            Lender = loan.Lender,
        };
    }
}
