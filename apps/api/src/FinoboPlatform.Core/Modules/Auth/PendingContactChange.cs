namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>One open contact change.</summary>
/// <param name="Id">The handle the caller holds, and the code's salt.</param>
/// <param name="NewValue">The contact the change moves the account to.</param>
/// <param name="SecretHash">The code's digest; the code itself is never stored.</param>
/// <param name="Attempts">Wrong codes presented so far.</param>
/// <param name="ExpiresAt">When the code stops being accepted.</param>
public sealed record PendingContactChange(
    Guid Id,
    string NewValue,
    string SecretHash,
    int Attempts,
    DateTimeOffset ExpiresAt)
{
    /// <summary>A change to <paramref name="newValue"/> under a fresh code that expires <see cref="ContactChangePolicy.CodeTtl"/> after <paramref name="now"/>.</summary>
    /// <returns>The change, and the code to send; only its digest is kept.</returns>
    public static (PendingContactChange PendingChange, string Code) WithNewCode(Guid id, string newValue, DateTimeOffset now)
    {
        var code = ContactChangeCode.Generate();

        return (
            new PendingContactChange(id, newValue, ContactChangeCode.Hash(id, code), Attempts: 0, now + ContactChangePolicy.CodeTtl),
            code);
    }
}
