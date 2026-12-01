using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Otp;

namespace FinoboPlatform.Api.Modules.Otp.Responses;

/// <summary>The code is on its way, and here is the challenge to answer it with.</summary>
/// <param name="Sent">Always true. A failure is an error envelope, never this body.</param>
/// <param name="ExpiresInSeconds">Seconds the code stays verifiable — 300.</param>
/// <param name="ChallengeToken">The signed challenge. Opaque: hand it back on verify, do not parse it.</param>
public sealed record SendOtpResponse(
    [property: JsonPropertyName("sent")][property: AllowedValues(true)] bool Sent,
    [property: JsonPropertyName("expiresInSeconds")][property: Range(1, int.MaxValue)] int ExpiresInSeconds,
    [property: JsonPropertyName("challengeToken")][property: MinLength(1)] string ChallengeToken)
{
    /// <summary>The published shape of a sent code.</summary>
    internal static SendOtpResponse From(OtpSent sent)
    {
        ArgumentNullException.ThrowIfNull(sent);

        return new SendOtpResponse(Sent: true, sent.ExpiresInSeconds, sent.ChallengeToken);
    }
}
