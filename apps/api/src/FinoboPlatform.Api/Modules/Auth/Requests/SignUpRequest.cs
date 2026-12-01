using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using CoreContracts = FinoboPlatform.Core.Contracts;

namespace FinoboPlatform.Api.Modules.Auth.Requests;

/// <summary>A registration to open, with no password: the server draws one (D145).</summary>
public sealed class SignUpRequest
{
    /// <summary>The email address to register, which the mailed code proves.</summary>
    [JsonPropertyName("email")]
    [Required]
    [EmailAddress]
    [RegularExpression(CoreContracts.Email.Pattern)]
    public required string Email { get; set; }

    // Trimmed in the setter: the contract trims before min(1), so trimming later would let spaces pass.
    /// <summary>Given name. Trimmed, then 1 to 120 characters.</summary>
    [JsonPropertyName("first_name")]
    [Required]
    [StringLength(CoreContracts.PersonName.MaximumLength, MinimumLength = CoreContracts.PersonName.MinimumLength)]
    public required string FirstName
    {
        get;
        set => field = value?.Trim()!;
    }

    /// <summary>Family name. Trimmed, then 1 to 120 characters.</summary>
    [JsonPropertyName("last_name")]
    [Required]
    [StringLength(CoreContracts.PersonName.MaximumLength, MinimumLength = CoreContracts.PersonName.MinimumLength)]
    public required string LastName
    {
        get;
        set => field = value?.Trim()!;
    }
}
