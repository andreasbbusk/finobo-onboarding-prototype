namespace FinoboPlatform.Core.Modules.Household;

/// <summary>
/// Household size caps, the fixed-expenses cap and the invite lifetime. Held once, here, so the write
/// paths, the SQL triggers and checks, and invite <c>expires_at</c> reference a name rather
/// than repeating the number. A person's income cap lives on the person module.
/// </summary>
public static class HouseholdFieldRules
{
    /// <summary>The most adults one household may have linked at once.</summary>
    public const int MaxHouseholdAdults = 2;

    /// <summary>The most children one household may have linked at once.</summary>
    public const int MaxChildren = 10;

    /// <summary>
    /// The largest fixed expenses a household may state, in kroner a month. An <c>int</c> because
    /// <c>[Range]</c> cannot take a <c>decimal</c> argument.
    /// </summary>
    public const int MaxFixedMonthlyExpensesDkk = 1_000_000;

    /// <summary>
    /// How long a live invite stays acceptable. The API writes <c>expires_at</c>.
    /// Not a SQL default, so tests can bind a shorter <c>Household:InviteTtl</c>
    /// without a migration.
    /// </summary>
    public static readonly TimeSpan InviteTtl = TimeSpan.FromDays(1);
}
