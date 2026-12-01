using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Auth;

namespace FinoboPlatform.Api.Modules.Auth.Requests;

/// <summary>The reset to finish, the code that was mailed to its address, and the new password.</summary>
public sealed class ConfirmPasswordResetRequest : IValidatableObject
{
    /// <summary>The handle the reset was opened under.</summary>
    [JsonPropertyName("flowId")]
    [Required]
    public required Guid FlowId { get; set; }

    /// <summary>The eight digits from the email. Exactly eight characters.</summary>
    [JsonPropertyName("code")]
    [Required]
    [StringLength(PasswordResetPolicy.CodeLength, MinimumLength = PasswordResetPolicy.CodeLength)]
    public required string Code { get; set; }

    /// <summary>The new password. 8 to 256 characters, and not trimmed.</summary>
    [JsonPropertyName(UpdatePasswordRequest.PasswordField)]
    [Required(AllowEmptyStrings = true)]
    [StringLength(AuthFieldRules.PasswordMaximumLength, MinimumLength = AuthFieldRules.PasswordMinimumLength)]
    public required string Password { get; set; }

    /// <summary>The new password again. No bounds of its own, so a short value fails on the match.</summary>
    [JsonPropertyName(UpdatePasswordRequest.ConfirmField)]
    [Required(AllowEmptyStrings = true)]
    public required string Confirm { get; set; }

    // Mirrored so the common refusal is a 400 before any session is revoked (D155).
    /// <summary>The two rules OpenAPI cannot express: the provider's password policy, and the match.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!AuthFieldRules.MeetsPasswordPolicy(Password))
        {
            yield return new ValidationResult(
                AuthFieldRules.PasswordPolicyMessage,
                [UpdatePasswordRequest.PasswordField]);
        }

        if (!string.Equals(Password, Confirm, StringComparison.Ordinal))
        {
            yield return new ValidationResult(
                UpdatePasswordRequest.MismatchMessage,
                [UpdatePasswordRequest.ConfirmField]);
        }
    }
}
