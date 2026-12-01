namespace FinoboPlatform.Core.Modules.Person;

/// <summary>
/// What the person module's failures reach the client with. Public because the 500s arise in
/// <c>Infrastructure</c>, the only layer that can read a SQLSTATE.
/// </summary>
public static class PersonMessages
{
    /// <summary>404 from <c>GET /person</c>: the caller has no person row.</summary>
    internal const string ProfileNotFound =
        "Person not found — complete signup before accessing your profile";

    /// <summary>404 from <c>PATCH /person</c>: the update matched no row, so there is none.</summary>
    internal const string UpdateProfileNotFound =
        "Person not found — complete signup before updating your profile";

    /// <summary>404 from <c>GET /person/consents</c>: the person lookup found no row.</summary>
    internal const string ConsentListNotFound =
        "Person not found — complete signup before accessing consents";

    /// <summary>404 from <c>PUT /person/consents/{type}</c>: <c>P0002</c> from the RPC.</summary>
    internal const string ConsentPersonNotFound =
        "Person not found — complete signup before recording consent";

    /// <summary>
    /// 500 from a profile or consent read the database refused. Not the funnel's 404: a dropped grant
    /// is an operator defect, and a 4xx never pages.
    /// </summary>
    public const string ReadFailed = "Failed to fetch person data";

    /// <summary>
    /// 500 from a profile or consent write the database refused, with the SQLSTATE logged
    /// and none of it on the wire.
    /// </summary>
    public const string WriteFailed = "Failed to write person data";
}
