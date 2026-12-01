using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using CoreContracts = FinoboPlatform.Core.Contracts;

namespace FinoboPlatform.Api.Modules.Auth.Requests;

/// <summary>The address the caller wants to move to, effective once both mailed codes are confirmed.</summary>
public sealed class UpdateEmailRequest
{
    /// <summary>The new email address.</summary>
    [JsonPropertyName("email")]
    [Required]
    [EmailAddress]
    [RegularExpression(CoreContracts.Email.Pattern)]
    public required string Email { get; set; }
}
