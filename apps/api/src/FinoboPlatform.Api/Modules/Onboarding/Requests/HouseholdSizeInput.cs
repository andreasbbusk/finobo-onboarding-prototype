using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Household;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

/// <summary>How many people live in the caller's household.</summary>
public sealed class HouseholdSizeInput
{
    /// <summary>Adults, the caller included.</summary>
    [JsonPropertyName("adults")]
    [Range(1, HouseholdFieldRules.MaxHouseholdAdults)]
    public required int Adults { get; set; }

    /// <summary>Children.</summary>
    [JsonPropertyName("children")]
    [Range(0, HouseholdFieldRules.MaxChildren)]
    public required int Children { get; set; }
}
