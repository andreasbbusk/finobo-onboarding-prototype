using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.Core.Modules.Household;

/// <summary>
/// One <c>platform.person</c> row belonging to the household, as read — before age and
/// seniority are derived. <paramref name="IsPartTime"/> is meaningless on an adult row; the
/// check constraint that guards it is what makes carrying it unconditionally harmless.
/// <paramref name="Economy"/> is the current income, or null when none was loaded.
/// </summary>
/// <param name="PersonId">The row's id.</param>
/// <param name="FirstName">Given name, or null.</param>
/// <param name="LastName">Family name, or null.</param>
/// <param name="DateOfBirth">Date of birth, or null.</param>
/// <param name="JobTitle">Job title, or null.</param>
/// <param name="HiredOn">Start date of the current job, or null.</param>
/// <param name="Email">Email, or null.</param>
/// <param name="Phone">Phone, or null.</param>
/// <param name="HasLogin">Whether this row has an auth user of its own.</param>
/// <param name="IsSelf">Whether this row is the caller.</param>
/// <param name="IsChild">Which array this row lands in: children when true, adults when false.</param>
/// <param name="IsPartTime">Whether a child member lives with the caller part time.</param>
/// <param name="Economy">Current income, or null when there is none. History is a separate read.</param>
public sealed record HouseholdMemberRow(
    Guid PersonId,
    string? FirstName,
    string? LastName,
    DateOnly? DateOfBirth,
    string? JobTitle,
    DateOnly? HiredOn,
    string? Email,
    string? Phone,
    bool HasLogin,
    bool IsSelf,
    bool IsChild,
    bool IsPartTime,
    CurrentIncome? Economy = null
    );
