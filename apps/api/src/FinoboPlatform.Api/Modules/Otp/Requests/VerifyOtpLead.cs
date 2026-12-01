using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Modules.Otp.Requests;

/// <summary>The optional lead payload attached to a verification: who proved the number, and where they came from.</summary>
public sealed class VerifyOtpLead
{
    /// <summary>Who the lead is. Required when a lead is sent at all.</summary>
    [JsonPropertyName("contact")]
    [Required]
    public required ContactInput Contact { get; set; }

    /// <summary>Where they came from. May be omitted.</summary>
    [JsonPropertyName("attribution")]
    public Attribution Attribution { get; set; } = null!;
}
