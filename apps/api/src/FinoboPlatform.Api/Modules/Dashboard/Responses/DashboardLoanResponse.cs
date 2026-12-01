using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Loans;

namespace FinoboPlatform.Api.Modules.Dashboard.Responses;

/// <summary>One of the caller's live loans.</summary>
/// <param name="Id">The loan's id, stable across reads, for keying a list on.</param>
/// <param name="Category">What kind of loan it is: <c>realkredit</c>, <c>banklaan</c> and so on. Free text.</param>
/// <param name="RemainingDebt">Kroner still owed, or null where nobody recorded any.</param>
/// <param name="InterestRate">Percent per year, or null where nobody recorded any.</param>
/// <param name="RateType">Whether the rate is fixed or variable, or null where unknown.</param>
/// <param name="RemainingTermYears">Whole years left to run, or null where unknown.</param>
/// <param name="RefinancingDate">Next refinancing date for a mortgage that has one, null otherwise.</param>
public sealed record DashboardLoanResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("category")] string? Category,
    [property: JsonPropertyName("remaining_debt")] decimal? RemainingDebt,
    [property: JsonPropertyName("interest_rate")] decimal? InterestRate,
    [property: JsonPropertyName("rate_type")] string? RateType,
    [property: JsonPropertyName("remaining_term_years")] int? RemainingTermYears,
    [property: JsonPropertyName("refinancing_date")] DateOnly? RefinancingDate)
{
    /// <summary>The published shape of one of the loan repository's loans.</summary>
    internal static DashboardLoanResponse From(Loan loan)
    {
        ArgumentNullException.ThrowIfNull(loan);

        return new DashboardLoanResponse(
            loan.Id,
            loan.Category,
            loan.RemainingDebt,
            loan.InterestRate,
            loan.RateType,
            loan.RemainingTermYears,
            loan.RefinancingDate);
    }
}
