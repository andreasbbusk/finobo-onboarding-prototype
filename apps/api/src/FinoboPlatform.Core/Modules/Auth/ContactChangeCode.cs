using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>A contact-change code and its stored digest.</summary>
public static class ContactChangeCode
{
    /// <summary>Digits in a code.</summary>
    public const int Length = 6;

    private const int Lowest = 100_000;

    private const int PastHighest = 1_000_000;

    // Cryptographic, or a predictable code would make the attempt cap pointless.
    /// <summary>A fresh six-digit code.</summary>
    public static string Generate() =>
        RandomNumberGenerator.GetInt32(Lowest, PastHighest).ToString(CultureInfo.InvariantCulture);

    // No work factor: six digits stay searchable regardless, so the attempt cap and rate limit
    // stop guessing. The digest keeps the code out of backups; the id salt defeats one shared table.
    /// <summary>The lowercase hex SHA-256 digest of the code, salted with the flow id.</summary>
    public static string Hash(Guid flowId, string code) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{flowId:D}:{code}")));
}
