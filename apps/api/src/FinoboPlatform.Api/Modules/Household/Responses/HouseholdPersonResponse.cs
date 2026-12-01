using System.Text.Json.Serialization;
using FinoboPlatform.Api.Modules.Person.Responses;
using FinoboPlatform.Core.Modules.Household;

namespace FinoboPlatform.Api.Modules.Household.Responses;

/// <summary>
/// A person in the household. <c>economy</c> is their income, or null when they have
/// none.
/// </summary>
/// <param name="Id">The person row's id.</param>
/// <param name="FirstName">Given name, or null.</param>
/// <param name="LastName">Family name, or null.</param>
/// <param name="DateOfBirth">Date of birth, or null.</param>
/// <param name="Age">Age in whole years, or null. Derived from <paramref name="DateOfBirth"/>.</param>
/// <param name="IsEighteenOrAbove">Whether the person is eighteen or older. Derived from <paramref name="DateOfBirth"/>.</param>
/// <param name="IsPartTime">Whether the person lives with the caller part time. False on an adult.</param>
/// <param name="JobTitle">Job title, or null.</param>
/// <param name="HiredOn">Start date of the current job, or null.</param>
/// <param name="SeniorityYears">Whole years in the current job, or null. Derived from <paramref name="HiredOn"/>.</param>
/// <param name="Economy">Current income, or null when there is none. History is a separate read.</param>
/// <param name="Email">Email, or null.</param>
/// <param name="Phone">Phone, or null.</param>
/// <param name="HasLogin">Whether this person has an account of their own. Never exposes the auth user id itself.</param>
/// <param name="IsSelf">Whether this person is the caller.</param>
public sealed record HouseholdPersonResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("first_name")] string? FirstName,
    [property: JsonPropertyName("last_name")] string? LastName,
    [property: JsonPropertyName("date_of_birth")] DateOnly? DateOfBirth,
    [property: JsonPropertyName("age")] int? Age,
    [property: JsonPropertyName("is_eighteen_or_above")] bool IsEighteenOrAbove,
    [property: JsonPropertyName("is_part_time")] bool IsPartTime,
    [property: JsonPropertyName("job_title")] string? JobTitle,
    [property: JsonPropertyName("hired_on")] DateOnly? HiredOn,
    [property: JsonPropertyName("seniority_years")] int? SeniorityYears,
    [property: JsonPropertyName("economy")] EconomyResponse? Economy,
    [property: JsonPropertyName("email")] string? Email,
    [property: JsonPropertyName("phone")] string? Phone,
    [property: JsonPropertyName("has_login")] bool HasLogin,
    [property: JsonPropertyName("is_self")] bool IsSelf)
{
    /// <summary>The published shape of a core person snapshot.</summary>
    internal static HouseholdPersonResponse From(HouseholdPersonSnapshot person)
    {
        ArgumentNullException.ThrowIfNull(person);

        return new HouseholdPersonResponse(
            person.PersonId,
            person.FirstName,
            person.LastName,
            person.DateOfBirth,
            person.Age,
            person.IsEighteenOrAbove,
            person.IsPartTime,
            person.JobTitle,
            person.HiredOn,
            person.SeniorityYears,
            person.Economy is { } economy ? EconomyResponse.From(economy) : null,
            Email: person.Email,
            Phone: person.Phone,
            HasLogin: person.HasLogin,
            IsSelf: person.IsSelf);
    }
}
