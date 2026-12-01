using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Auth;
using CoreContracts = FinoboPlatform.Core.Contracts;

namespace FinoboPlatform.Api.Modules.Auth.Requests;

// Public: AddValidation's source generator silently skips internal types (RequestDtoContractTests).

/// <summary>Email and password, exchanged for a session.</summary>
public sealed class LoginRequest
{
    // [EmailAddress] publishes format: email; the pattern matches z.email(), which the attribute
    // alone does not (it accepts a@b).
    /// <summary>The account's email address.</summary>
    [JsonPropertyName("email")]
    [Required]
    [EmailAddress]
    [RegularExpression(CoreContracts.Email.Pattern)]
    public required string Email { get; set; }

    // AllowEmptyStrings plus [MinLength]: a plain [Required] refuses whitespace that the contract's
    // untrimmed min(8) accepts. Every untrimmed password, token and confirmation carries the pair.
    /// <summary>The account password. At least 8 characters, and not trimmed, so spaces count.</summary>
    [JsonPropertyName("password")]
    [Required(AllowEmptyStrings = true)]
    [MinLength(AuthFieldRules.PasswordMinimumLength)]
    public required string Password { get; set; }
}
