using System.Security.Cryptography;

namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>The password a registration is finished with, which the customer never sees (D145).</summary>
public static class HiddenPassword
{
    /// <summary>Characters drawn, between the tenant's floor of 8 and its ceiling of 256.</summary>
    private const int Length = 24;

    private const string Lowercase = "abcdefghijkmnopqrstuvwxyz";

    private const string Uppercase = "ABCDEFGHJKLMNPQRSTUVWXYZ";

    private const string Digits = "23456789";

    // A subset of AuthFieldRules.PasswordSymbols, minus what a form body or JSON could mangle or trim.
    private const string Symbols = "@#$%^&*-_!+=";

    private const string EveryClass = Lowercase + Uppercase + Digits + Symbols;

    /// <summary>A fresh password the tenant's documented rule accepts.</summary>
    /// <returns><see cref="Length"/> characters with at least one of each of the four classes.</returns>
    public static string Generate()
    {
        var drawn = new char[Length];

        drawn[0] = OneOf(Lowercase);
        drawn[1] = OneOf(Uppercase);
        drawn[2] = OneOf(Digits);
        drawn[3] = OneOf(Symbols);

        for (var index = 4; index < Length; index++)
        {
            drawn[index] = OneOf(EveryClass);
        }

        // Otherwise the four guaranteed classes sit in a fixed order, a pattern in the password.
        RandomNumberGenerator.Shuffle(drawn.AsSpan());

        return new string(drawn);
    }

    private static char OneOf(string alphabet) => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
}
