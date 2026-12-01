using System.Security.Cryptography;
using System.Text;

namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>The keyed hash a booking attempt identifies its person by, so no email is stored.</summary>
public sealed class MeetingEmailKey
{
    private readonly byte[] _secret;

    /// <summary>Binds the key to its secret.</summary>
    /// <param name="secret">The value bound from <c>Meetings:EmailKeySecret</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="secret"/> is empty.</exception>
    public MeetingEmailKey(string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);

        _secret = Encoding.UTF8.GetBytes(secret);
    }

    /// <summary>HMAC-SHA256 of the trimmed, lowercased email, in lowercase hex.</summary>
    public string Of(string email)
    {
        ArgumentNullException.ThrowIfNull(email);

        return Convert.ToHexStringLower(
            HMACSHA256.HashData(_secret, Encoding.UTF8.GetBytes(email.Trim().ToLowerInvariant())));
    }
}
