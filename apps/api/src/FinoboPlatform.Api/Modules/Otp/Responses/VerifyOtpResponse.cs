using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Otp;

namespace FinoboPlatform.Api.Modules.Otp.Responses;

/// <summary>The number is proved, and here is the proof.</summary>
/// <param name="Verified">Always true. A failure is an error envelope, never this body.</param>
/// <param name="PhoneVerifiedToken">The signed proof of the number. Opaque: present it, do not parse it.</param>
/// <param name="ExpiresInSeconds">Seconds that proof is accepted — 3600.</param>
public sealed record VerifyOtpResponse(
    [property: JsonPropertyName("verified")][property: AllowedValues(true)] bool Verified,
    [property: JsonPropertyName("phoneVerifiedToken")][property: MinLength(1)] string PhoneVerifiedToken,
    [property: JsonPropertyName("expiresInSeconds")][property: Range(1, int.MaxValue)] int ExpiresInSeconds)
{
    /// <summary>The published shape of a verified number.</summary>
    internal static VerifyOtpResponse From(OtpVerified phoneProof)
    {
        ArgumentNullException.ThrowIfNull(phoneProof);

        return new VerifyOtpResponse(
            Verified: true,
            phoneProof.PhoneVerifiedToken,
            phoneProof.ExpiresInSeconds);
    }
}
