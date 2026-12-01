using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Auth;

namespace FinoboPlatform.Api.Modules.Auth.Requests;

/// <summary>The change in progress, and the code mailed for the step being confirmed.</summary>
public sealed class ConfirmEmailChangeRequest
{
    /// <summary>The handle the change was started under.</summary>
    [JsonPropertyName("flowId")]
    [Required]
    public required Guid FlowId { get; set; }

    /// <summary>The six digits from the email. Exactly six characters.</summary>
    [JsonPropertyName("code")]
    [Required]
    [StringLength(ContactChangeCode.Length, MinimumLength = ContactChangeCode.Length)]
    public required string Code { get; set; }
}
