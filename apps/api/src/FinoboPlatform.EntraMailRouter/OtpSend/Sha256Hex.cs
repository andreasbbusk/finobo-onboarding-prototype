using System.Security.Cryptography;
using System.Text;

namespace FinoboPlatform.EntraMailRouter.OtpSend;

/// <summary>The lowercase hex SHA-256 of a string's UTF-8 bytes.</summary>
internal static class Sha256Hex
{
    /// <summary>The digest of <paramref name="text"/>.</summary>
    internal static string Of(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
