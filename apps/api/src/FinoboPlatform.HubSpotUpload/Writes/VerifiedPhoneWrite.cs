using FinoboPlatform.Core.Primitives;

namespace FinoboPlatform.HubSpotUpload.Writes;

/// <summary>The number a contact proved by OTP as a contact write: the phone and the conversion point only.</summary>
internal static class VerifiedPhoneWrite
{
    /// <summary>The write of <paramref name="phone"/>, canonical E.164, to the contact found by <paramref name="email"/>.</summary>
    internal static ContactWrite From(string email, string phone)
    {
        var properties = new ContactProperties();

        properties.Set(ContactPropertyNames.Phone, ContactPhone.Spaced(phone));
        properties.Set(ContactPropertyNames.ConversionPoint, ContactWrite.ConversionPoint);

        return ContactWrite.For(email, properties);
    }
}
