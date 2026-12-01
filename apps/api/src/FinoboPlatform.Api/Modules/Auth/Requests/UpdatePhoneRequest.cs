using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Contracts;

namespace FinoboPlatform.Api.Modules.Auth.Requests;

/// <summary>The number the caller wants to move to, effective once the texted code is confirmed.</summary>
public sealed class UpdatePhoneRequest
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
