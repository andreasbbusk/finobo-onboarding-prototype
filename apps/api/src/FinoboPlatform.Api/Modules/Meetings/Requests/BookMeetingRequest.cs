using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Api.Modules.Otp.Requests;
using FinoboPlatform.Api.OpenApi.Document;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Meetings;
using CoreContracts = FinoboPlatform.Core.Contracts;

namespace FinoboPlatform.Api.Modules.Meetings.Requests;

// Public: AddValidation's source generator silently skips internal types (RequestDtoContractTests).

/// <summary>Who books, and which of the link's free times they chose.</summary>
public sealed class BookMeetingRequest
{
    /// <summary>Given name, 1 to 120 characters. Surrounding whitespace is trimmed.</summary>
    [JsonPropertyName("firstName")]
    [Required]
    [StringLength(PersonName.MaximumLength, MinimumLength = PersonName.MinimumLength)]
    public required string FirstName
    {
        get;
        set => field = value?.Trim()!;
    }

    /// <summary>Family name, 1 to 120 characters. Surrounding whitespace is trimmed.</summary>
    [JsonPropertyName("lastName")]
    [Required]
    [StringLength(PersonName.MaximumLength, MinimumLength = PersonName.MinimumLength)]
    public required string LastName
    {
        get;
        set => field = value?.Trim()!;
    }

    /// <summary>
    /// Email address, at most 100 characters. It identifies the person and receives the invitation.
    /// </summary>
    [JsonPropertyName("email")]
    [Required]
    [EmailAddress]
    [RegularExpression(CoreContracts.Email.Pattern)]
    [MaxLength(CoreContracts.LeadFieldLengths.Email)]
    public required string Email { get; set; }

    /// <summary>The chosen slot's <c>startsAt</c>, as <c>GET /meetings/slots</c> answered it.</summary>
    [JsonPropertyName("startsAt")]
    public required DateTimeOffset StartsAt { get; set; }

    /// <summary>
    /// Which answer to the economic check led to the booking card, <c>result_yes</c> or <c>result_no</c>.
    /// The booking's PostHog event carries it. May be omitted.
    /// </summary>
    [JsonPropertyName("placement")]
    [OptionalAllowedValues("result_yes", "result_no")]
    public string Placement { get; set; } = null!;

    /// <summary>One to ten consent decisions; booking requires marketing consent.</summary>
    [JsonPropertyName("consents")]
    [Required]
    [MinLength(1)]
    [MaxLength(LeadFieldLengths.Consents)]
    public required IReadOnlyList<ContactConsentInput> Consents { get; set; }

    /// <summary>Who books, as the domain is told about it, with the number their proof verified.</summary>
    internal MeetingAttendee ToAttendee(string phone) =>
        new(FirstName, LastName, Email, phone, ContactConsentInput.HasMarketingConsent(Consents));
}
