namespace FinoboPlatform.Api.Modules.Address;

/// <summary>
/// The paths, the tag and the operation ids this module publishes. An operation id names
/// the client's route constant: <c>searchAddress</c> becomes <c>SEARCH_ADDRESS_ROUTE</c>.
/// </summary>
internal static class AddressRoutes
{
    /// <summary>The module's route prefix.</summary>
    internal const string Address = "/address";

    /// <summary>Autocomplete over Danish addresses.</summary>
    internal const string Search = "/search";

    /// <summary>Everything known about one address.</summary>
    internal const string Enrich = "/enrich";

    /// <summary>The OpenAPI tag every route here carries.</summary>
    internal const string Tag = "address";

    /// <summary>Operation id for <c>GET /address/search</c>.</summary>
    internal const string SearchOperation = "searchAddress";

    /// <summary>Operation id for <c>POST /address/enrich</c>.</summary>
    internal const string EnrichOperation = "enrichAddress";
}
