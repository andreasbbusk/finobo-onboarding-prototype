using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.Identity.Payloads;

/// <summary>The directory attributes a registration is started with, in Graph's spellings.</summary>
/// <param name="DisplayName">Both names, as a directory listing shows them.</param>
internal sealed record RegistrationAttributes(
    [property: JsonPropertyName("givenName")] string GivenName,
    [property: JsonPropertyName("surname")] string Surname,
    [property: JsonPropertyName("displayName")] string DisplayName);
