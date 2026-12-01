using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.Api.Modules.Person.Responses;

/// <summary>The caller's current state for every consent type.</summary>
/// <param name="Consents">
/// One entry per consent type, in a fixed order. A type never decided is present with
/// <c>granted: false</c>, so the list is a complete state set.
/// </param>
public sealed record GetConsentsResponse(
    [property: JsonPropertyName("consents")] IReadOnlyList<Consent> Consents)
{
    /// <summary>The published shape of the caller's consent decisions.</summary>
    internal static GetConsentsResponse From(IEnumerable<ConsentDecision> decisions) =>
        new([.. decisions.Select(Consent.From)]);
}
