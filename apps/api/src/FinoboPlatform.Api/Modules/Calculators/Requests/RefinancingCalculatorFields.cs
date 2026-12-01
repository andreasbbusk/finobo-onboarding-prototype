using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Api.Modules.Onboarding;
using FinoboPlatform.Api.OpenApi.Document;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using ApiOnboarding = FinoboPlatform.Api.Modules.Onboarding.Requests;

namespace FinoboPlatform.Api.Modules.Calculators.Requests;

// Each route takes the postcode its own way, so it is on the subtypes. Order -1 keeps these two
// ahead of the signed-in route's zipCode, which the serializer otherwise writes first.

/// <summary>A case to calculate without the property's postcode: what the property is worth and the loans on it.</summary>
public abstract class RefinancingCalculatorFields : IValidatableObject
{
    // At least 1 kr., or the loan-to-value division overflows.
    /// <summary>What the property is worth, in kroner. At least 1.</summary>
    [JsonPropertyName("propertyValue")]
    [JsonPropertyOrder(-1)]
    [Range(1d, DanishKroner.MaximumAmountBound)]
    [MaxDecimals(DanishKroner.Decimals)]
    public required decimal PropertyValue { get; set; }

    // Supplied by the client like the value itself, so trusting it changes nothing on either route.
    /// <summary>
    /// Where <c>propertyValue</c> came from: <c>avm</c>, <c>last_sale</c> or <c>public_valuation</c>
    /// as <c>estimatedValueSignal</c> said, or <c>user_input</c> where the customer set it.
    /// </summary>
    [JsonPropertyName("valueSource")]
    [JsonPropertyOrder(-1)]
    [Required]
    [AllowedValues(
        PropertyValueSignals.Avm,
        PropertyValueSignals.LastSale,
        PropertyValueSignals.PublicValuation,
        PropertyValueSources.UserInput)]
    public required string ValueSource { get; set; }

    /// <summary>
    /// The loans the case is about: at least one, and within each category's limit.
    /// </summary>
    [JsonPropertyName("loans")]
    [Required]
    [MinLength(LoanFieldRules.MinLoans)]
    [MaxLength(LoanFieldRules.MaxLoans)]
    public required IReadOnlyList<ApiOnboarding.LoanInput> Loans { get; set; }

    /// <summary>The per-category limits no published JSON Schema keyword enforces.</summary>
    public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        LoanFieldRules.ValidatePerCategory(Loans, nameof(Loans));

    // Protected, so the serializer neither reads nor publishes it.
    /// <summary>The postcode the case is calculated with.</summary>
    protected abstract int CalculationZipCode { get; }

    /// <summary>The case as the Director takes it.</summary>
    internal RefinancingRequest ToRequest() =>
        new(
            new CalculatorProperty(new CalculatorValuation(PropertyValue, ValueSources.Parse(ValueSource)), CalculationZipCode),
            [.. Loans.Select(loan => StatedLoan.From(loan.ToLoan()))]);
}
