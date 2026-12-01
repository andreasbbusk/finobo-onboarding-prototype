using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Auth;

namespace FinoboPlatform.Api.Modules.Auth.Requests;

/// <summary>A new password, typed twice.</summary>
public sealed class UpdatePasswordRequest : IValidatableObject
{
    /// <summary>
    /// What a confirmation mismatch is rejected with — a key and not a sentence, because
    /// <c>apps/web</c> reads it as one.
    /// </summary>
    internal const string MismatchMessage = "passwords_do_not_match";

    /// <summary>The contract's path for the password, and the key its refusal is reported under.</summary>
    internal const string PasswordField = "password";

    /// <summary>The contract's path for the confirmation, and the key its refusal is reported under.</summary>
    internal const string ConfirmField = "confirm";

    /// <summary>The new password. 8 to 256 characters, and not trimmed.</summary>
    [JsonPropertyName(PasswordField)]
    [Required(AllowEmptyStrings = true)]
    [StringLength(AuthFieldRules.PasswordMaximumLength, MinimumLength = AuthFieldRules.PasswordMinimumLength)]
    public required string Password { get; set; }

    /// <summary>The new password again. No bounds of its own, so a short value fails on the match.</summary>
    [JsonPropertyName(ConfirmField)]
    [Required(AllowEmptyStrings = true)]
    public required string Confirm { get; set; }

    // The wire names rather than nameof: the details map keys the client reads have to be the
    // contract's paths, and nameof would publish them PascalCase.
    /// <summary>The two rules OpenAPI cannot express: the tenant's password policy, and the match.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!AuthFieldRules.MeetsPasswordPolicy(Password))
        {
            yield return new ValidationResult(AuthFieldRules.PasswordPolicyMessage, [PasswordField]);
        }

        if (!string.Equals(Password, Confirm, StringComparison.Ordinal))
        {
            yield return new ValidationResult(MismatchMessage, [ConfirmField]);
        }
    }
}
