using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

/// <summary>One loan registered against the property, with the provider's estimates of where it stands today.</summary>
internal sealed record HousingLoan
{
    /// <summary>The provider's Danish loan type, such as <c>Realkredit lån</c>.</summary>
    [JsonPropertyName("loan_type")]
    public string? LoanType { get; init; }

    /// <summary>The estimated outstanding principal in kroner; null or 0 on an old lien.</summary>
    [JsonPropertyName("principal_balance")]
    public decimal? PrincipalBalance { get; init; }

    /// <summary>The yearly interest rate in percent, without the contribution.</summary>
    [JsonPropertyName("interest_rate")]
    public decimal? InterestRatePercent { get; init; }

    /// <summary>The yearly contribution charged on the debt, in percent.</summary>
    [JsonPropertyName("contribution_rate")]
    public decimal? ContributionRatePercent { get; init; }

    /// <summary>The years left, with fractions such as 25.75.</summary>
    [JsonPropertyName("remaining_loan_term")]
    public decimal? RemainingLoanTermYears { get; init; }

    /// <summary>The provider's rate variant, such as <c>Fastforrentet</c>, <c>Variabelt</c> or <c>CITA6</c>.</summary>
    [JsonPropertyName("loan_variant")]
    public string? LoanVariant { get; init; }

    /// <summary>The next refinancing date, on a loan that has one.</summary>
    [JsonPropertyName("refinance_date")]
    public DateOnly? RefinanceDate { get; init; }

    /// <summary>The lender's name, such as <c>Totalkredit</c>.</summary>
    [JsonPropertyName("lender")]
    public string? Lender { get; init; }

    /// <summary>The registered creditor's CVR, the underpanthaver's on an ejerpantebrev.</summary>
    [JsonPropertyName("lender_vat")]
    [JsonConverter(typeof(IntOrNullConverter))]
    public int? LenderVat { get; init; }

    /// <summary>The CVR of whoever submitted the loan's registration.</summary>
    [JsonPropertyName("registration_submitter_vat")]
    [JsonConverter(typeof(IntOrNullConverter))]
    public int? RegistrationSubmitterVat { get; init; }
}
