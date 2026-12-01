using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Modules.Auth.Requests;

/// <summary>The opaque refresh token, exchanged for a fresh session.</summary>
public sealed class RefreshRequest
{
    /// <summary>The <c>refreshToken</c> from a previous session response.</summary>
    [JsonPropertyName("refreshToken")]
    [Required(AllowEmptyStrings = true)]
    [MinLength(1)]
    public required string RefreshToken { get; set; }
}
