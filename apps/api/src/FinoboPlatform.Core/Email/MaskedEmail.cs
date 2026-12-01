namespace FinoboPlatform.Core.Email;

/// <summary>Renders an address for a mail that may reach someone else: enough for its owner to recognise, too little to learn it.</summary>
public static class MaskedEmail
{
    /// <summary>The first character, <c>***</c>, then <c>@</c> and the full domain.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Nothing precedes the last <c>@</c>.</exception>
    public static string Of(string address)
    {
        ArgumentNullException.ThrowIfNull(address);

        var at = address.LastIndexOf('@');
        ArgumentOutOfRangeException.ThrowIfLessThan(at, 1, nameof(address));

        return string.Concat(address.AsSpan(0, 1), "***", address.AsSpan(at));
    }
}
