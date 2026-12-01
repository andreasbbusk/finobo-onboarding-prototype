using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.Api.Modules.Person.Responses;

/// <summary>Current consent state for a single type.</summary>
/// <param name="ConsentType">
/// Which consent: <c>marketing_information</c>, <c>customer_service_communication</c> or <c>one_to_one</c>.
/// </param>
/// <param name="Granted">The caller's latest recorded decision. False for a type never decided.</param>
public sealed record Consent(
    [property: JsonPropertyName("consent_type")] ConsentType ConsentType,
    [property: JsonPropertyName("granted")] bool Granted)
{
    /// <summary>The published shape of a core consent decision.</summary>
    internal static Consent From(ConsentDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);

        return new Consent(decision.Type, decision.Granted);
    }
}
