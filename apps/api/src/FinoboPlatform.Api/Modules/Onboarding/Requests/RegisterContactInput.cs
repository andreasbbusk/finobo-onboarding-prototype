using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using ApiOtp = FinoboPlatform.Api.Modules.Otp.Requests;
using CoreContracts = FinoboPlatform.Core.Contracts;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

/// <summary>A person's contact details at account creation. The mobile number is required here.</summary>
public sealed class RegisterContactInput
{
    /// <summary>Given name, 1 to 120 characters. Trimmed.</summary>
    [JsonPropertyName("firstName")]
    [Required]
    [StringLength(CoreContracts.PersonName.MaximumLength, MinimumLength = CoreContracts.PersonName.MinimumLength)]
    public required string FirstName
    {
        get;
        set => field = value?.Trim()!;
    }

    /// <summary>Family name, 1 to 120 characters. Trimmed.</summary>
    [JsonPropertyName("lastName")]
    [Required]
    [StringLength(CoreContracts.PersonName.MaximumLength, MinimumLength = CoreContracts.PersonName.MinimumLength)]
    public required string LastName
    {
        get;
        set => field = value?.Trim()!;
    }

    /// <summary>Email address. This is where the confirmation link is sent.</summary>
    [JsonPropertyName("email")]
    [Required]
    [EmailAddress]
    [RegularExpression(CoreContracts.Email.Pattern)]
    public required string Email { get; set; }

    /// <summary>
    /// Mobile number in E.164, <c>+45</c> and eight digits. Must be the one the OTP funnel verified.
    /// </summary>
    // Both spellings are needed: the required modifier publishes it and makes an absent
    // key a 400, and [Required] makes an explicit null or an empty string one —
    // [RegularExpression] passes both.
    [JsonPropertyName("phone")]
    [Required]
    [RegularExpression(CoreContracts.DanishPhone.E164Pattern)]
    public required string Phone
    {
        get;
        set => field = value?.Trim()!;
    }

    /// <summary>At least one consent decision. Contact details are never stored without one.</summary>
    [JsonPropertyName("consents")]
    [Required]
    [MinLength(1)]
    public required IReadOnlyList<ApiOtp.ContactConsentInput> Consents { get; set; }
}
