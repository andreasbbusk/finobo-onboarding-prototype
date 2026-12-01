using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Contracts;

// The required and optional field shapes follow docs/api/reference/schema-emission.md.
namespace FinoboPlatform.Api.Modules.Otp.Requests;

// Strict per type, not app-wide: an app-wide setting would refuse keys most other contracts
// accept (docs/api/modules/otp.md).
/// <summary>The number to send a verification code to. Strict: any key not listed here is a 400.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class SendOtpRequest
{
    /// <summary>
    /// Danish mobile number in canonical E.164 — <c>+45</c> then eight digits, the first of
    /// which is 2 to 9. Surrounding whitespace is trimmed before the format is checked.
    /// </summary>
    [JsonPropertyName("phone")]
    [Required]
    [RegularExpression(DanishPhone.E164Pattern)]
    public required string Phone
    {
        get;
        set => field = value?.Trim()!;
    }
}
