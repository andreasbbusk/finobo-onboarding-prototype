using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Modules.Auth.Requests;

// Only the flow id, so a caller cannot name the address the code goes to.
/// <summary>The open registration whose code should be mailed again.</summary>
public sealed class VerifyEmailRequest
{
    /// <summary>The handle the registration was opened under.</summary>
    [JsonPropertyName("flowId")]
    [Required]
    public required Guid FlowId { get; set; }
}
