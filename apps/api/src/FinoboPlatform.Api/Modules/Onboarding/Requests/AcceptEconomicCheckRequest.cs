using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Api.Modules.Otp.Requests;
using CoreContracts = FinoboPlatform.Core.Contracts;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

// Public: AddValidation's source generator silently skips internal types (RequestDtoContractTests).

/// <summary>The caller's answer to the economic check, and the result they were shown.</summary>
public sealed class AcceptEconomicCheckRequest
{
    /// <summary>The answer: <c>true</c> accepts the economic check, <c>false</c> declines it.</summary>
    // The required modifier and no [Required]: on a bool the attribute rejects only
    // null, so `{}` would otherwise bind as false and pass.
    [JsonPropertyName("acceptedEconomicCheck")]
    public required bool AcceptedEconomicCheck { get; set; }

    // The proof carries only the phone, and no account exists yet to read an address from.
    /// <summary>The email address the contact step collected, at most 100 characters.</summary>
    [JsonPropertyName("email")]
    [Required]
    [EmailAddress]
    [RegularExpression(CoreContracts.Email.Pattern)]
    [MaxLength(CoreContracts.LeadFieldLengths.Email)]
    public required string Email { get; set; }

    /// <summary>One to ten consent decisions; the answer reaches HubSpot only with marketing consent.</summary>
    [JsonPropertyName("consents")]
    [Required]
    [MinLength(1)]
    [MaxLength(CoreContracts.LeadFieldLengths.Consents)]
    public required IReadOnlyList<ContactConsentInput> Consents { get; set; }

    /// <summary>The projection the caller was shown when they answered. Absent when the calculation failed, and then the answer is not queued for HubSpot.</summary>
    [JsonPropertyName("result")]
    public AcceptedCalculation Result { get; set; } = null!;
}
