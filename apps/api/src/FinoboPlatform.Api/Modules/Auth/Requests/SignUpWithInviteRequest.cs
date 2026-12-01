using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using CoreContracts = FinoboPlatform.Core.Contracts;

namespace FinoboPlatform.Api.Modules.Auth.Requests;

/// <summary>A registration to open for the person an invite names; the address and first name come from that person.</summary>
public sealed class SignUpWithInviteRequest
{
    /// <summary>The raw token from the invite link. Never the hash.</summary>
    [JsonPropertyName("inviteToken")]
    [Required]
    [MinLength(1)]
    public required string InviteToken
    {
        get;
        set => field = value?.Trim()!;
    }

    /// <summary>Family name, which the invite never carries. Trimmed, then 1 to 120 characters.</summary>
    [JsonPropertyName("last_name")]
    [Required]
    [StringLength(CoreContracts.PersonName.MaximumLength, MinimumLength = CoreContracts.PersonName.MinimumLength)]
    public required string LastName
    {
        get;
        set => field = value?.Trim()!;
    }
}
