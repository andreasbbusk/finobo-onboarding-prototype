using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

/// <summary>The household to estimate fixed monthly expenses for.</summary>
public sealed class EstimateFixedExpensesRequest : IValidatableObject
{
    /// <summary>How many adults and children live in the household.</summary>
    [JsonPropertyName("household")]
    [Required]
    public required HouseholdSizeInput Household { get; set; }

    /// <summary>Each adult's gross salary. The estimate uses the sum of those given, and the household's base alone without any.</summary>
    [JsonPropertyName("income")]
    public HouseholdIncomeInput? Income { get; set; }

    /// <summary>No second salary without a second adult.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        HouseholdIncomeInput.ValidateAgainst(Income, Household, nameof(Income));
}
