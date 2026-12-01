namespace FinoboPlatform.Core.Modules.Household;

/// <summary>What <c>GET /household</c> answers: the caller's household and its members.</summary>
public sealed record HouseholdSnapshot(
    Guid Id,
    IReadOnlyList<HouseholdPersonSnapshot> Adults,
    IReadOnlyList<HouseholdPersonSnapshot> Children,
    HouseholdInviteSnapshot? Invite)
{
    /// <summary>The snapshot <paramref name="household"/> produces, with ages and seniority as of today.</summary>
    public static HouseholdSnapshot Of(Household household)
    {
        ArgumentNullException.ThrowIfNull(household);

        return new HouseholdSnapshot(
            household.Id,
            [.. household.Members.Where(member => !member.IsChild).Select(member => HouseholdPersonSnapshot.Of(member))],
            [.. household.Members.Where(member => member.IsChild).Select(member => HouseholdPersonSnapshot.Of(member))],
            household.Invite);
    }

    /// <summary>Whole years from <paramref name="since"/> until today, or null where <paramref name="since"/> is null.</summary>
    internal static int? WholeYearsSince(DateOnly? since)
    {
        if (since is not { } date)
        {
            return null;
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var years = today.Year - date.Year;

        // The naive subtraction counts the calendar year, not the anniversary — a
        // birthday later this year still reads as one year older without this check.
        return date > today.AddYears(-years) ? years - 1 : years;
    }
}
