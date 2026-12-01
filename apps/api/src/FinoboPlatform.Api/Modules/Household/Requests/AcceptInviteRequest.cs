using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

// Public because the source generator behind AddValidation resolves only public types
// and skips an internal one with no diagnostic, which would leave the document
// publishing constraints nothing enforces. RequestDtoContractTests is the guard.
namespace FinoboPlatform.Api.Modules.Household.Requests;

/// <summary>The raw invite token from the landing page's Accept button. Never the hash.</summary>
public sealed class AcceptInviteRequest
{
    [JsonPropertyName("token")]
    [Required]
    [MinLength(1)]
    public required string Token
    {
        get;
        set => field = value?.Trim()!;
    }
}
