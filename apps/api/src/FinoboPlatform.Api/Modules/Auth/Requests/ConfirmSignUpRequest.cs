using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Auth;

namespace FinoboPlatform.Api.Modules.Auth.Requests;

/// <summary>The registration to finish, and the code that was mailed to the address it registers.</summary>
public sealed class ConfirmSignUpRequest
{
    /// <summary>The handle the registration was opened under.</summary>
    [JsonPropertyName("flowId")]
    [Required]
    public required Guid FlowId { get; set; }

    /// <summary>The eight digits from the email. Exactly eight characters.</summary>
    [JsonPropertyName("code")]
    [Required]
    [StringLength(SignUpPolicy.CodeLength, MinimumLength = SignUpPolicy.CodeLength)]
    public required string Code { get; set; }
}
