using FinoboPlatform.Core.Modules.Household;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>How long a sent invite stays acceptable. See <c>apps/api/docs/modules/household.md</c>.</summary>
public sealed class HouseholdOptions
{
    /// <summary>Configuration section this binds from.</summary>
    public const string SectionName = "Household";

    /// <summary>
    /// <c>Household:InviteTtl</c> (<c>Household__InviteTtl</c>). Defaults to
    /// <see cref="HouseholdFieldRules.InviteTtl"/> so tests can bind a shorter value
    /// without a migration.
    /// </summary>
    public TimeSpan InviteTtl { get; set; } = HouseholdFieldRules.InviteTtl;
}
