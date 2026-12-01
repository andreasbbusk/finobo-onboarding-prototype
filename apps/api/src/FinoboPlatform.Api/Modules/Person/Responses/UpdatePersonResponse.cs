using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.Api.Modules.Person.Responses;

/// <summary>
/// The caller's profile as stored after the update. Same keys as <c>GET /person</c>, plus <c>id</c>.
/// </summary>
/// <param name="Id">The person id every other row of theirs hangs off.</param>
/// <param name="FirstName">Given name, or null.</param>
/// <param name="LastName">Family name, or null.</param>
/// <param name="Address">Street address, or null.</param>
/// <param name="ZipCode">Danish postcode, or null.</param>
/// <param name="City">Town, or null.</param>
/// <param name="Email">Sign-in email. Read-only here — change it through the auth endpoints.</param>
/// <param name="Phone">Verified phone in E.164. Read-only here.</param>
public sealed record UpdatePersonResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("first_name")] string? FirstName,
    [property: JsonPropertyName("last_name")] string? LastName,
    [property: JsonPropertyName("address")] string? Address,
    [property: JsonPropertyName("zip_code")] int? ZipCode,
    [property: JsonPropertyName("city")] string? City,
    [property: JsonPropertyName("email")] string? Email,
    [property: JsonPropertyName("phone")] string? Phone)
{
    /// <summary>The published shape of a core person profile, with its id.</summary>
    internal static UpdatePersonResponse From(PersonProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return new UpdatePersonResponse(
            profile.Id,
            profile.FirstName,
            profile.LastName,
            profile.Address,
            profile.ZipCode,
            profile.City,
            profile.Email,
            profile.Phone);
    }
}
