using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using CoreContracts = FinoboPlatform.Core.Contracts;

namespace FinoboPlatform.Api.Modules.Auth.Requests;

/// <summary>The address to open a password reset for. The answer is 202 either way.</summary>
public sealed class ForgotPasswordRequest
{
    /// <summary>The account's email address.</summary>
    [JsonPropertyName("email")]
    [Required]
    [EmailAddress]
    [RegularExpression(CoreContracts.Email.Pattern)]
    public required string Email { get; set; }
}
