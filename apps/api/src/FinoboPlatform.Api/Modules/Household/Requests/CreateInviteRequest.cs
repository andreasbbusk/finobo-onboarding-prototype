using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Person;
using CoreContracts = FinoboPlatform.Core.Contracts;

// Public because the source generator behind AddValidation resolves only public types
// and skips an internal one with no diagnostic, which would leave the document
// publishing constraints nothing enforces. RequestDtoContractTests is the guard.
namespace FinoboPlatform.Api.Modules.Household.Requests;

/// <summary>Who to invite. Required: email and first name. Job, dates and income are a later person patch, not this body.</summary>
public sealed class CreateInviteRequest
{
    // Both attributes, and neither is redundant: [EmailAddress] is what publishes
    // format: email, and the pattern is what makes the server as strict as z.email(),
    // which the attribute alone is not — it accepts a@b and a@b.dk. Trim before
    // those run: send looks the address up, and padding would miss an existing person.
    /// <summary>The address to invite. Surrounding whitespace is trimmed before the format is checked.</summary>
    [JsonPropertyName("email")]
    [Required]
    [EmailAddress]
    [RegularExpression(CoreContracts.Email.Pattern)]
    public required string Email
    {
        get;
        set => field = value?.Trim()!;
    }

    /// <summary>Given name. Trimmed, then 1 to 120 characters.</summary>
    [JsonPropertyName("first_name")]
    [Required]
    [StringLength(PersonFieldRules.NameMaximumLength, MinimumLength = PersonFieldRules.NameMinimumLength)]
    public required string FirstName
    {
        get;
        set => field = value?.Trim()!;
    }

    /// <summary>The invite to send.</summary>
    internal HouseholdInvite ToInvite() => new(Email, FirstName);
}
