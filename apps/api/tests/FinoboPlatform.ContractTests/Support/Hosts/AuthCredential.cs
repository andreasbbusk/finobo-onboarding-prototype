namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>What a request to an auth endpoint presents; public because a <c>[MemberData]</c> argument's type must be.</summary>
public enum AuthCredential
{
    /// <summary>Nothing at all — the routes that exist to obtain a session.</summary>
    None,

    /// <summary>The caller's own access token.</summary>
    Session,

    /// <summary>A machine caller's shared secret.</summary>
    ServiceToken,
}
