namespace FinoboPlatform.Core.Contracts;

/// <summary>
/// The one phone format the contracts accept: strict E.164 for a Danish subscriber
/// number. See <c>docs/api/reference/schema-emission.md</c>.
/// </summary>
public static class DanishPhone
{
    /// <summary><c>+45</c> and eight ASCII digits, the first of them 2-9; .NET's <c>\d</c> would admit any Unicode digit.</summary>
    public const string E164Pattern = @"^\+45[2-9][0-9]{7}$";
}
