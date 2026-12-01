namespace FinoboPlatform.Core.Modules.Address;

/// <summary>What the address module answers with. Clients branch on the code, never on the text.</summary>
public static class AddressMessages
{
    /// <summary>502 from <c>POST /address/search</c>: the provider did not answer.</summary>
    public const string SearchFailed = "Address search failed";

    /// <summary>502 from <c>POST /address/enrich</c>: the provider did not answer.</summary>
    public const string EnrichFailed = "Address enrichment failed";

    /// <summary>404: the provider knows no property at that slug.</summary>
    public const string PropertyNotFound = "Property not found";

    /// <summary>The slug was present but nothing but whitespace.</summary>
    public const string SlugRequired = "slug is required";

    /// <summary>The slug is not one the provider could have issued.</summary>
    public const string SlugMalformed =
        "slug must be at most 200 characters of a-z, digits and hyphens, with at least one letter or digit";

    /// <summary>The query is too long, has a character no address has, or has no letter or digit.</summary>
    public const string QueryNotSearchable =
        "query must be at most 200 characters of letters, digits, whitespace and address punctuation, with at least one letter or digit";
}
