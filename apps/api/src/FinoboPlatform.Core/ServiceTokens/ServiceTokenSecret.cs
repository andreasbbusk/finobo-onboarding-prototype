using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace FinoboPlatform.Core.ServiceTokens;

/// <summary>
/// Mints a service token and reduces one to the value the database stores. Nothing here
/// compares a secret — see <c>docs/api/shared/service-tokens.md</c>.
/// </summary>
public static class ServiceTokenSecret
{
    private const int TokenBytes = 32;

    /// <summary>The stored form of a token: lower-case hex SHA-256 of the raw secret.</summary>
    public static string Hash(string rawToken)
    {
        ArgumentNullException.ThrowIfNull(rawToken);

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
    }

    /// <summary>A new high-entropy secret, URL-safe so it survives a header and a copy-paste.</summary>
    public static string Generate() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
}
