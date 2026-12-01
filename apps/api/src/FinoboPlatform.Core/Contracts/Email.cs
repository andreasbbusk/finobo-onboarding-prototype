namespace FinoboPlatform.Core.Contracts;

/// <summary>
/// The one email format the contracts accept — Zod's <c>z.email()</c> in C#, which
/// <c>[EmailAddress]</c> alone is far laxer than. See <c>docs/api/reference/schema-emission.md</c>.
/// </summary>
public static class Email
{
    /// <summary>Spelled exactly as Zod's <c>regexes.email</c>, anchored at both ends.</summary>
    public const string Pattern =
        @"^(?:[A-Za-z0-9_'+\-]+\.)*[A-Za-z0-9_'+\-]*[A-Za-z0-9_+-]@(?:[A-Za-z0-9][A-Za-z0-9\-]*\.)+[A-Za-z]{2,}$";
}
