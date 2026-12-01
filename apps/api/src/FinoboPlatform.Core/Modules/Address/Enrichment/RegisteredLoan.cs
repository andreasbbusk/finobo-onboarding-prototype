using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Loans;

namespace FinoboPlatform.Core.Modules.Address.Enrichment;

/// <summary>A mortgage or bank loan registered against a property, as the provider estimates it.</summary>
public sealed record RegisteredLoan
{
    /// <summary><see cref="LoanCategories.Mortgage"/> or <see cref="LoanCategories.BankLoan"/>.</summary>
    [JsonPropertyName("category")]
    public required string Category { get; init; }

    /// <summary>The outstanding principal in kroner.</summary>
    [JsonPropertyName("remainingDebt")]
    public required decimal RemainingDebt { get; init; }

    /// <summary>The yearly rate in percent to two decimals, interest plus contribution; null where the provider lacks either.</summary>
    [JsonPropertyName("interestRate")]
    public required decimal? InterestRate { get; init; }

    /// <summary>Whole years left, 0 to 50, and 30 where the provider's term falls outside that; null where it has none.</summary>
    [JsonPropertyName("remainingTermYears")]
    public required int? RemainingTermYears { get; init; }

    // Required, so a row stored before these six existed fails to deserialize and is fetched again.
    /// <summary><see cref="LoanRateTypes.Fixed"/> or <see cref="LoanRateTypes.Variable"/>; null where the provider named no variant.</summary>
    [JsonPropertyName("rateType")]
    public required string? RateType { get; init; }

    /// <summary><see cref="LoanVariableSubtypes.FKort"/> on a CITA6 loan, null on any other.</summary>
    [JsonPropertyName("variableSubtype")]
    public required string? VariableSubtype { get; init; }

    /// <summary>The next refinancing date; null where the provider has none.</summary>
    [JsonPropertyName("refinancingDate")]
    public required DateOnly? RefinancingDate { get; init; }

    /// <summary>The lender's name as the provider spells it, for display; null where it has none.</summary>
    [JsonPropertyName("lender")]
    public required string? Lender { get; init; }

    /// <summary>The creditor's CVR as eight digits, the underpanthaver's on an ejerpantebrev; null where the provider has none.</summary>
    [JsonPropertyName("lenderCvr")]
    public required string? LenderCvr { get; init; }

    /// <summary>The CVR of whoever submitted the loan's registration, as eight digits; null where the provider has none.</summary>
    [JsonPropertyName("registrationSubmitterCvr")]
    public required string? RegistrationSubmitterCvr { get; init; }
}
