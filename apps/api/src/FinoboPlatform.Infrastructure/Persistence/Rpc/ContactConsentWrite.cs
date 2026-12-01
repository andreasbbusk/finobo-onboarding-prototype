namespace FinoboPlatform.Infrastructure.Persistence.Rpc;

// One type: five adjacent string parameters are transposable, and swapping a name or a contact field
// writes wrong PII no type check catches.

/// <summary>What <c>platform.save_contact_with_consents</c> takes, minus the person id.</summary>
/// <param name="FirstName">Rejected by the function if empty.</param>
/// <param name="LastName">Rejected by the function if empty.</param>
/// <param name="Email">Rejected by the function if empty.</param>
/// <param name="ConsentsJson">Consent events; an empty array is refused, so PII cannot land unconsented.</param>
/// <param name="Source">Consent source, always stated: the function's default would mislabel provenance.</param>
/// <param name="Phone">Optional; NULL leaves the person's phone unchanged.</param>
public sealed record ContactConsentWrite(
    string FirstName,
    string LastName,
    string Email,
    string ConsentsJson,
    string Source,
    string? Phone = null);
