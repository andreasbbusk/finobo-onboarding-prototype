using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.Core.Primitives;

namespace FinoboPlatform.HubSpotUpload.Writes;

/// <summary>The initial lead as a contact write: the contact, its attribution and visit, and the conversion.</summary>
internal static class LeadWrite
{
    private const string Country = "Danmark";

    private const string QuizName = "Platform Onboarding";

    private const string LegalBasis = "Freely given consent from contact";

    private const string Marketable = "true";

    /// <summary>The write for <paramref name="lead"/>, dated by <paramref name="now"/>.</summary>
    internal static ContactWrite From(LeadSubmission lead, DateTimeOffset now)
    {
        var properties = new ContactProperties();

        AddContact(properties, lead.Contact);
        AttributionProperties.Add(properties, lead.Attribution, lead.Visit);
        VisitProperties.Add(properties, lead.Visit);
        AddConversion(properties, now);

        return ContactWrite.For(lead.Contact.Email, properties);
    }

    private static void AddContact(ContactProperties properties, LeadContact contact)
    {
        properties.Set(ContactPropertyNames.FirstName, contact.FirstName);
        properties.Set(ContactPropertyNames.LastName, contact.LastName);
        properties.Set(ContactPropertyNames.Country, Country);

        if (contact.Phone is { } phone)
        {
            properties.Set(ContactPropertyNames.Phone, ContactPhone.Spaced(phone));
        }
    }

    private static void AddConversion(ContactProperties properties, DateTimeOffset now)
    {
        properties.Set(ContactPropertyNames.ConversionPoint, ContactWrite.ConversionPoint);
        properties.Set(ContactPropertyNames.QuizName, QuizName);
        properties.Set(ContactPropertyNames.MarketingEventDate, MarketingEventDate(now));
        properties.Set(ContactPropertyNames.LegalBasis, LegalBasis);
        properties.Set(ContactPropertyNames.MarketableStatus, Marketable);
    }

    // The day is the one it is in Denmark.
    private static string MarketingEventDate(DateTimeOffset now) =>
        ContactDate.MidnightUtc(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, DanishTime.Zone).Date));
}
