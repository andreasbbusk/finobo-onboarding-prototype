using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Otp;

namespace FinoboPlatform.Api.Modules.Otp.Requests;

/// <summary>
/// The code the caller typed, and an optional lead to record with it. The challenge travels
/// as the <c>finobo_otp_challenge</c> cookie, not in this body.
/// </summary>
public sealed class VerifyOtpRequest
{
    /// <summary>The four digits from the message. Exactly four characters.</summary>
    [JsonPropertyName("code")]
    [Required]
    [StringLength(OtpCode.Length, MinimumLength = OtpCode.Length)]
    public required string Code { get; set; }

    /// <summary>Contact and attribution to record once the number is proved. May be omitted.</summary>
    [JsonPropertyName("lead")]
    public VerifyOtpLead Lead { get; set; } = null!;
}
