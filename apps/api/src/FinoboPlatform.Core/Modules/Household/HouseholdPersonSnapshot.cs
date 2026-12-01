using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.Core.Modules.Household;

/// <summary>
/// One household member with age and seniority derived. Adults and children are this
/// same shape; which GET array they sit in is <see cref="HouseholdMemberRow.IsChild"/>.
/// </summary>
/// <param name="PersonId">The person row's id.</param>
/// <param name="FirstName">Given name, or null.</param>
/// <param name="LastName">Family name, or null.</param>
/// <param name="DateOfBirth">Date of birth, or null.</param>
/// <param name="Age">Whole years old, or null. Derived from <paramref name="DateOfBirth"/>.</param>
/// <param name="IsEighteenOrAbove">Whether the person is eighteen or older. False where <paramref name="DateOfBirth"/> is null.</param>
/// <param name="IsPartTime">Whether the person lives with the caller part time. False on an adult.</param>
/// <param name="JobTitle">Job title, or null.</param>
/// <param name="HiredOn">Start date of the current job, or null.</param>
/// <param name="SeniorityYears">Whole years in the current job, or null. Derived from <paramref name="HiredOn"/>.</param>
/// <param name="Economy">Current income, or null when there is none. History is a separate read.</param>
/// <param name="Email">Email, or null.</param>
/// <param name="Phone">Phone, or null.</param>
/// <param name="HasLogin">Whether this person has an account of their own.</param>
/// <param name="IsSelf">Whether this person is the caller.</param>
public sealed record HouseholdPersonSnapshot(
    Guid PersonId,
    string? FirstName,
    string? LastName,
    DateOnly? DateOfBirth,
    int? Age,
    bool IsEighteenOrAbove,
    bool IsPartTime,
    string? JobTitle,
    DateOnly? HiredOn,
    int? SeniorityYears,
    CurrentIncome? Economy,
    string? Email,
    string? Phone,
    bool HasLogin,
    bool IsSelf)
{
    /// <summary>Derives a member snapshot from <paramref name="row"/>, with ages as of today.</summary>
    internal static HouseholdPersonSnapshot Of(HouseholdMemberRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        int? age = HouseholdSnapshot.WholeYearsSince(row.DateOfBirth);
        bool isEighteenOrAbove = age >= PersonFieldRules.AdultAgeYears;
        int? seniority = HouseholdSnapshot.WholeYearsSince(row.HiredOn);

        return new HouseholdPersonSnapshot(
            row.PersonId,
            row.FirstName,
            row.LastName,
            row.DateOfBirth,
            age,
            isEighteenOrAbove,
            row.IsPartTime,
            row.JobTitle,
            row.HiredOn,
            seniority,
            row.Economy,
            row.Email,
            row.Phone,
            row.HasLogin,
            row.IsSelf);
    }
}
