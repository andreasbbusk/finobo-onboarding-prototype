using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Person;

// Positional, so every key is published as required, null ones included. See
// docs/api/reference/schema-emission.md.
namespace FinoboPlatform.Api.Modules.Person.Responses;

/// <summary>
/// The caller's profile. Every key is always present, an unfilled field null. There is no
/// <c>id</c> — the caller is always the authenticated user.
/// </summary>
/// <param name="FirstName">Given name, or null.</param>
/// <param name="LastName">Family name, or null.</param>
/// <param name="Address">Street address, or null.</param>
/// <param name="ZipCode">Danish postcode, or null.</param>
/// <param name="City">Town, or null.</param>
/// <param name="Email">Sign-in email. Read-only here — change it through the auth endpoints.</param>
/// <param name="Phone">Verified phone in E.164. Read-only here.</param>
public sealed record GetPersonResponse(
    [property: JsonPropertyName("first_name")] string? FirstName,
    [property: JsonPropertyName("last_name")] string? LastName,
    [property: JsonPropertyName("address")] string? Address,
    [property: JsonPropertyName("zip_code")] int? ZipCode,
    [property: JsonPropertyName("city")] string? City,
    [property: JsonPropertyName("email")] string? Email,
    [property: JsonPropertyName("phone")] string? Phone)
{
    /// <summary>The published shape of a core person profile.</summary>
    internal static GetPersonResponse From(PersonProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return new GetPersonResponse(
            profile.FirstName,
            profile.LastName,
            profile.Address,
            profile.ZipCode,
            profile.City,
            profile.Email,
            profile.Phone);
    }
}
