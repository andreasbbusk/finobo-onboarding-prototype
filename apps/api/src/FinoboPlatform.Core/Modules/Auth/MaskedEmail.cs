namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>An address shown at the code step so the invitee knows which inbox to check, without disclosing it.</summary>
public static class MaskedEmail
{
    private const char Mask = '•';

    /// <summary>The local part's first character, one mask per remaining character, then the domain unchanged.</summary>
    /// <returns>
    /// All masks where the local part is missing or a single character.
    /// </returns>
    public static string Of(string email)
    {
        ArgumentNullException.ThrowIfNull(email);

        var at = email.LastIndexOf('@');

        if (at < 1)
        {
            return new string(Mask, email.Length);
        }

        // One character is the whole local part, so keeping it would publish the address.
        if (at == 1)
        {
            return string.Concat(Mask.ToString(), email.AsSpan(at));
        }

        return string.Concat(email.AsSpan(0, 1), new string(Mask, at - 1), email.AsSpan(at));
    }
}
