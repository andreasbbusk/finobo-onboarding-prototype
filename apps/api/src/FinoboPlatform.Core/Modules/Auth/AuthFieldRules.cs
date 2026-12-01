namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>The auth request bounds and the tenant's password rule, mirrored so a refusal is a 400 first (D155).</summary>
public static class AuthFieldRules
{
    /// <summary>Shortest password the tenant accepts.</summary>
    public const int PasswordMinimumLength = 8;

    /// <summary>Longest password the tenant accepts.</summary>
    public const int PasswordMaximumLength = 256;

    /// <summary>How many of the four character classes a password has to carry.</summary>
    public const int PasswordCharacterClasses = 3;

    /// <summary>The tenant's symbol class, which is also the only punctuation it allows.</summary>
    public const string PasswordSymbols = "@#$%^&*-_!+=[]{}|\\:',.?/`~\"();<> ";

    /// <summary>The rejection for a password the tenant would refuse; a key, not a sentence.</summary>
    public const string PasswordPolicyMessage = "password_policy";

    /// <summary>Whether the tenant's documented password rule accepts the password.</summary>
    /// <returns>May still be refused by the tenant's banned-password list, which cannot be mirrored.</returns>
    public static bool MeetsPasswordPolicy(string? password) =>
        password is { Length: >= PasswordMinimumLength and <= PasswordMaximumLength }
        && password.All(IsAllowed)
        && CharacterClassesIn(password) >= PasswordCharacterClasses;

    private static bool IsAllowed(char character) =>
        char.IsAsciiLetterOrDigit(character) || IsSymbol(character);

    private static bool IsSymbol(char character) => PasswordSymbols.Contains(character);

    private static int CharacterClassesIn(string password) =>
        Count(password.Any(char.IsAsciiLetterLower))
        + Count(password.Any(char.IsAsciiLetterUpper))
        + Count(password.Any(char.IsAsciiDigit))
        + Count(password.Any(IsSymbol));

    private static int Count(bool present) => present ? 1 : 0;
}
