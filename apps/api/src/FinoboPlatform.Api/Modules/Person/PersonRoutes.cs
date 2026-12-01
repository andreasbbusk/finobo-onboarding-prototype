namespace FinoboPlatform.Api.Modules.Person;

/// <summary>
/// The paths, the tag and the operation ids this module publishes. An operation id names
/// the client's route constant, and a <c>{brace}</c> path parameter is emitted as the
/// <c>:colon</c> shape <c>apps/web</c> builds URLs with.
/// </summary>
internal static class PersonRoutes
{
    /// <summary>The module's route prefix, and the profile itself.</summary>
    internal const string Person = "/person";

    /// <summary>Every consent type and the caller's decision on it.</summary>
    internal const string Consents = "/consents";

    /// <summary>One consent type, addressed by its wire name.</summary>
    internal const string Consent = "/consents/{type}";

    /// <summary>Another household member, addressed by their person id.</summary>
    internal const string HouseholdPerson = "/{id}";

    /// <summary>That member's current income pair.</summary>
    internal const string Economy = "/{id}/economy";

    /// <summary>That member's recorded income figures, oldest first.</summary>
    internal const string EconomyHistory = "/{id}/economy/history";

    /// <summary>The OpenAPI tag every route here carries.</summary>
    internal const string Tag = "person";

    /// <summary>Operation id for <c>GET /person</c>.</summary>
    internal const string GetPersonOperation = "getPerson";

    /// <summary>Operation id for <c>PATCH /person</c>.</summary>
    internal const string UpdatePersonOperation = "updatePerson";

    /// <summary>Operation id for <c>PATCH /person/{id}</c>.</summary>
    internal const string UpdateHouseholdPersonOperation = "updateHouseholdPerson";

    /// <summary>Operation id for <c>GET /person/{id}/economy</c>.</summary>
    internal const string GetEconomyOperation = "getPersonEconomy";

    /// <summary>Operation id for <c>GET /person/{id}/economy/history</c>.</summary>
    internal const string GetEconomyHistoryOperation = "getPersonEconomyHistory";

    /// <summary>Operation id for <c>GET /person/consents</c>.</summary>
    internal const string GetConsentsOperation = "getConsents";

    /// <summary>Operation id for <c>PUT /person/consents/{type}</c>.</summary>
    internal const string UpdateConsentOperation = "updateConsent";
}
