using System.Globalization;
using System.Security.Cryptography;

namespace FinoboPlatform.Core.Modules.Otp;

/// <summary>The four-digit code itself, and how one is drawn.</summary>
public static class OtpCode
{
    /// <summary>Digits in a code.</summary>
    public const int Length = 4;

    /// <summary>Lowest value a code may take, so every code is exactly four digits.</summary>
    private const int Lowest = 1_000;

    /// <summary>One past the highest.</summary>
    private const int PastHighest = 10_000;

    // RandomNumberGenerator and not Random: this is the only secret in the pre-account
    // flow, and a predictable one would make the attempt lock beside it pointless.
    /// <summary>A fresh code from the cryptographic generator.</summary>
    public static string Generate() =>
        RandomNumberGenerator.GetInt32(Lowest, PastHighest).ToString(CultureInfo.InvariantCulture);
}
