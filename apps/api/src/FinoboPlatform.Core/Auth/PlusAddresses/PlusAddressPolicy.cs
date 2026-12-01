using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.Core.Auth.PlusAddresses;

/// <summary>Refuses plus addresses, which would let one inbox open any number of accounts.</summary>
public sealed class PlusAddressPolicy(PlusAddressMode mode)
{
    /// <summary>The request field a refusal is reported under.</summary>
    public const string Field = "email";

    /// <summary>The refusal under <see cref="PlusAddressMode.RefuseAll"/>.</summary>
    public const string RefusedMessage =
        "Email addresses with a + are not accepted, as one inbox could open several accounts";

    /// <summary>The refusal under <see cref="PlusAddressMode.FinoboDomainOnly"/>.</summary>
    public const string RefusedOutsideFinoboMessage =
        "Email addresses with a + are accepted on finobo.dk only, as one inbox could open several accounts";

    private const string FinoboDomain = "finobo.dk";

    /// <summary>Whether <paramref name="address"/> may hold an account.</summary>
    /// <returns>True for a null address, which carries no plus.</returns>
    public bool Allows(string? address)
    {
        if (address is null)
        {
            return true;
        }

        // The last @, so a quoted local part holding one still splits at the domain.
        var at = address.LastIndexOf('@');
        var localPart = at < 0 ? address : address[..at];
        var domain = at < 0 ? string.Empty : address[(at + 1)..];

        return !localPart.Contains('+', StringComparison.Ordinal)
            || (mode == PlusAddressMode.FinoboDomainOnly
                && string.Equals(domain, FinoboDomain, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Refuses <paramref name="address"/> unless <see cref="Allows"/> accepts it.</summary>
    /// <exception cref="BadRequestException">The address is refused; reported against <see cref="Field"/>.</exception>
    public void ThrowIfRefused(string? address)
    {
        if (Allows(address))
        {
            return;
        }

        throw BadRequestException.FromRequestValidation(
            new Dictionary<string, string[]>(StringComparer.Ordinal) { [Field] = [Message] });
    }

    private string Message =>
        mode == PlusAddressMode.FinoboDomainOnly ? RefusedOutsideFinoboMessage : RefusedMessage;
}
