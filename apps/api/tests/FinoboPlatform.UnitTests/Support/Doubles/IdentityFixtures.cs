using FinoboPlatform.Core.Identity.Sessions;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>The account and session <see cref="ScriptedIdentityProvider"/> answers with.</summary>
internal static class IdentityFixtures
{
    /// <summary>The account behind every scripted session — the tenant's <c>oid</c> for it.</summary>
    internal static readonly Guid AccountId = Guid.Parse("2b7f4c1e-9a3d-4c8b-9f21-5a6d0e3b7c44");

    /// <summary>The address the account signs in with, which the token carries as <c>preferred_username</c>.</summary>
    internal const string Username = "kunde@finobo.dk";

    /// <summary>The access token every scripted session carries.</summary>
    internal const string AccessToken = "scripted-access-token";

    /// <summary>A session, which is what every issuing call answers with.</summary>
    internal static IdentitySession Session() =>
        new(AccountId, Username, AccessToken, "scripted-refresh-token", ExpiresAt: 1_800_000_000);
}
