using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.Identity.Payloads;

/// <summary>A native-authentication response body; each step returns a different subset.</summary>
internal sealed record NativeAuthenticationPayload
{
    /// <summary>Echoed on the next call in the same flow.</summary>
    [JsonPropertyName("continuation_token")]
    public string? ContinuationToken { get; init; }

    /// <summary>The customer's access token.</summary>
    [JsonPropertyName("access_token")]
    public string? AccessToken { get; init; }

    /// <summary>The customer's refresh token.</summary>
    [JsonPropertyName("refresh_token")]
    public string? RefreshToken { get; init; }

    /// <summary>Access-token lifetime in seconds.</summary>
    [JsonPropertyName("expires_in")]
    public long? ExpiresIn { get; init; }

    /// <summary>The provider's error code on a refusal.</summary>
    [JsonPropertyName("error")]
    public string? Error { get; init; }

    /// <summary>How far a password reset has got, on the poll step only.</summary>
    [JsonPropertyName("status")]
    public string? Status { get; init; }
}
