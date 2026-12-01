namespace FinoboPlatform.Infrastructure.Identity;

/// <summary>The Graph <c>$filter</c> that finds an account by its email sign-in identity.</summary>
internal static class GraphIdentityFilter
{
    /// <summary>Matches the identity <paramref name="email"/> holds on <paramref name="issuer"/>.</summary>
    internal static string For(string email, string issuer) =>
        $"identities/any(c:c/issuerAssignedId eq {Literal(email)} and c/issuer eq {Literal(issuer)})";

    // OData escapes a quote inside a string literal by doubling it.
    private static string Literal(string value) => $"'{value.Replace("'", "''", StringComparison.Ordinal)}'";
}
