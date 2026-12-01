using Azure.Core;

namespace FinoboPlatform.Infrastructure.Persistence.Connection;

/// <summary>Turns an Entra credential into the password Azure Database for PostgreSQL expects.</summary>
public static class EntraDatabaseToken
{
    /// <summary>The scope an access token for Azure Database for PostgreSQL is issued against.</summary>
    public const string Scope = "https://ossrdbms-aad.database.windows.net/.default";

    /// <summary>The request the credential is asked for.</summary>
    public static TokenRequestContext RequestContext { get; } = new([Scope]);

    /// <summary>Acquires an access token and returns it as the password to present.</summary>
    public static async ValueTask<string> PasswordAsync(
        TokenCredential credential,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credential);

        var token = await credential
            .GetTokenAsync(RequestContext, cancellationToken);

        return token.Token;
    }
}
