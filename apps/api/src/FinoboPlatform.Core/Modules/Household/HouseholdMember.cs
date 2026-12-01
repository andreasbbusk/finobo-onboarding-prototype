namespace FinoboPlatform.Core.Modules.Household;

/// <summary>A member to link. Only <paramref name="IsChild"/> is required.</summary>
/// <param name="IsChild">Chooses the cap and which GET array the row lands in.</param>
/// <param name="JobTitle">Null on a child.</param>
/// <param name="HiredOn">Null on a child.</param>
/// <param name="IsPartTime">Whether a child lives with the caller part time.</param>
/// <param name="GrossIncomeMonthly">Null leaves the database default of 0.</param>
/// <param name="NetIncomeMonthly">Null leaves the database default of 0.</param>
public sealed record HouseholdMember(
    bool IsChild,
    string? FirstName,
    string? LastName,
    DateOnly? DateOfBirth,
    string? JobTitle,
    DateOnly? HiredOn,
    string? Email,
    string? Phone,
    bool IsPartTime,
    decimal? GrossIncomeMonthly,
    decimal? NetIncomeMonthly);
