using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Auth;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

// Public: AddValidation's source generator silently skips internal types (RequestDtoContractTests).

/// <summary>The registration to finish, and the code that was mailed to the case's address.</summary>
public sealed class ConfirmAccountRequest
{
    /// <summary>The handle <c>POST /onboarding/create-account</c> answered with.</summary>
    [JsonPropertyName("flowId")]
    [Required]
    public required Guid FlowId { get; set; }

    /// <summary>The eight digits from the email. Exactly eight characters.</summary>
    [JsonPropertyName("code")]
    [Required]
    [StringLength(SignUpPolicy.CodeLength, MinimumLength = SignUpPolicy.CodeLength)]
    public required string Code { get; set; }
}
