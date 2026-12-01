using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.Core.Modules.Onboarding;
using ApiOtp = FinoboPlatform.Api.Modules.Otp.Requests;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

// Public: AddValidation's source generator silently skips internal types (RequestDtoContractTests).

/// <summary>The initial lead from the contact step, sent before the number is proved.</summary>
public sealed class SubmitLeadRequest
{
    /// <summary>Who the lead is. The number is usually still absent at this step.</summary>
    [JsonPropertyName("contact")]
    [Required]
    public required ApiOtp.ContactInput Contact { get; set; }

    /// <summary>Where they came from. May be omitted.</summary>
    [JsonPropertyName("attribution")]
    public ApiOtp.Attribution Attribution { get; set; } = null!;

    /// <summary>The browser visit it was sent from. May be omitted.</summary>
    [JsonPropertyName("visit")]
    public Visit Visit { get; set; } = null!;

    /// <summary>The lead as the analytics event is told about it.</summary>
    internal InitialLead ToInitialLead() =>
        new(Attribution?.HasCampaignAttribution() ?? false, Attribution?.Utm());

    // Safe to call only behind the validation filter, which guarantees the contact and its required members.
    /// <summary>The lead as the HubSpot upload is handed it.</summary>
    /// <param name="clientIp">The address the request is attributed to, which the browser cannot report itself.</param>
    internal LeadSubmission ToLeadSubmission(string clientIp) =>
        new()
        {
            Contact = ContactOf(Contact),
            Attribution = Attribution is null ? null : AttributionOf(Attribution),
            Visit = Visit is null ? null : VisitOf(Visit, clientIp),
        };

    private static LeadContact ContactOf(ApiOtp.ContactInput contact) =>
        new()
        {
            FirstName = contact.FirstName,
            LastName = contact.LastName,
            Email = contact.Email,
            Phone = contact.Phone,
        };

    private static LeadAttribution AttributionOf(ApiOtp.Attribution attribution) =>
        new()
        {
            UtmSource = attribution.UtmSource,
            UtmMedium = attribution.UtmMedium,
            UtmCampaign = attribution.UtmCampaign,
            UtmContent = attribution.UtmContent,
            Gclid = attribution.Gclid,
            Fbclid = attribution.Fbclid,
            Ttclid = attribution.Ttclid,
            Hutk = attribution.Hutk,
            NpPartnershipAttr = attribution.NpPartnershipAttr,
            Ga = attribution.Ga,
            GaSession = attribution.GaSession,
            Fbp = attribution.Fbp,
            Fbc = attribution.Fbc,
            GclAu = attribution.GclAu,
            Ttp = attribution.Ttp,
            LiFatId = attribution.LiFatId,
            LandingPage = attribution.LandingPage,
        };

    private static LeadVisit VisitOf(Visit visit, string clientIp) =>
        new()
        {
            CookieConsentMarketing = visit.CookieConsentMarketing,
            CookieConsentStatistics = visit.CookieConsentStatistics,
            PageLocation = visit.PageLocation,
            UserAgent = visit.UserAgent,
            PosthogDistinctId = visit.PosthogDistinctId,
            // The resolver answers "" for no address, so the upload sees one form of absent: null.
            ClientIp = string.IsNullOrEmpty(clientIp) ? null : clientIp,
        };
}
