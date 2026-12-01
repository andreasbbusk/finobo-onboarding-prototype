using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Auth;

namespace FinoboPlatform.Api.Modules.Auth.Requests;

/// <summary>The change in progress, and the code texted to the new number.</summary>
public sealed class ConfirmPhoneChangeRequest
{
    /// <summary>The handle the change was started under.</summary>
    [JsonPropertyName("flowId")]
    [Required]
    public required Guid FlowId { get; set; }

    /// <summary>The six digits from the SMS. Exactly six characters.</summary>
    [JsonPropertyName("code")]
    [Required]
    [StringLength(ContactChangeCode.Length, MinimumLength = ContactChangeCode.Length)]
    public required string Code { get; set; }
}
