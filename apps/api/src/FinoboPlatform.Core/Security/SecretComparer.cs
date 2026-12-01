using System.Security.Cryptography;
using System.Text;

namespace FinoboPlatform.Core.Security;

/// <summary>
/// Constant-time comparison of a presented secret: a plain <c>==</c> returns at the first
/// differing byte, leaking the matching prefix length to a caller who can time it.
/// </summary>
public static class SecretComparer
{
    /// <summary>Compares the two secrets without leaking where they diverge.</summary>
    public static bool Matches(string? provided, string? expected)
    {
        if (provided is null || expected is null)
        {
            return false;
        }

        // No length check first: FixedTimeEquals already returns false on a length mismatch, and a check
        // would add the early return this avoids.
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(provided),
            Encoding.UTF8.GetBytes(expected));
    }
}
