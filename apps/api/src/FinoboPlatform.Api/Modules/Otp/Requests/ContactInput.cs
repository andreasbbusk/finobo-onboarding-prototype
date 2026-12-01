using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Contracts;
using CoreContracts = FinoboPlatform.Core.Contracts;

namespace FinoboPlatform.Api.Modules.Otp.Requests;

/// <summary>A person's contact details and the consents they gave with them.</summary>
public sealed class ContactInput
{
    /// <summary>Given name, 1 to 120 characters. Surrounding whitespace is trimmed.</summary>
    [JsonPropertyName("firstName")]
    [Required]
    [StringLength(PersonName.MaximumLength, MinimumLength = PersonName.MinimumLength)]
    public required string FirstName
    {
        get;
        set => field = value?.Trim()!;
    }

    /// <summary>Family name, 1 to 120 characters. Surrounding whitespace is trimmed.</summary>
    [JsonPropertyName("lastName")]
    [Required]
    [StringLength(PersonName.MaximumLength, MinimumLength = PersonName.MinimumLength)]
    public required string LastName
    {
        get;
        set => field = value?.Trim()!;
    }

    // Both attributes, and neither is redundant: [EmailAddress] is what publishes
    // format: email, and the pattern is what makes the server as strict as z.email(),
    // which the attribute alone is not — it accepts a@b and a@b.dk.
    /// <summary>
    /// Email address, at most 100 characters. A domain with a dot is required, so <c>a@b</c> and a
    /// trailing dot are rejected.
    /// </summary>
    [JsonPropertyName("email")]
    [Required]
    [EmailAddress]
    [RegularExpression(CoreContracts.Email.Pattern)]
    [MaxLength(LeadFieldLengths.Email)]
    public required string Email { get; set; }

    /// <summary>Mobile number in canonical E.164 — <c>+45</c> and eight digits. May be omitted.</summary>
    [JsonPropertyName("phone")]
    [RegularExpression(DanishPhone.E164Pattern)]
    public string Phone
    {
        get;
        set => field = value?.Trim()!;
    } = null!;

    /// <summary>One to ten consent decisions. Personal data is never collected without one.</summary>
    [JsonPropertyName("consents")]
    [Required]
    [MinLength(1)]
    [MaxLength(LeadFieldLengths.Consents)]
    public required IReadOnlyList<ContactConsentInput> Consents { get; set; }
}
