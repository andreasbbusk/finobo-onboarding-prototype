using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Dashboard;

// Positional, so every key is published as required, null ones included. See
// docs/api/reference/schema-emission.md.
namespace FinoboPlatform.Api.Modules.Dashboard.Responses;

/// <summary>
/// The four headline figures. Each is a plain number, never a formatted string, and null
/// where the rows behind it are absent — which is not the same as zero.
/// </summary>
/// <param name="TotalDebt">Kroner owed across the caller's live loans. Null where they have none.</param>
/// <param name="AverageInterestRate">
/// Percent per year, weighted by remaining debt. Null where no loan carries both a debt and a rate.
/// </param>
/// <param name="PropertyValue">Kroner, from their newest valuation. Null where none exists.</param>
/// <param name="LoanToValue">
/// Debt as a fraction of that valuation, so 0.8 is 80 percent. Null where either side is missing.
/// </param>
public sealed record DashboardStatsResponse(
    [property: JsonPropertyName("total_debt")] decimal? TotalDebt,
    [property: JsonPropertyName("avg_interest_rate")] decimal? AverageInterestRate,
    [property: JsonPropertyName("property_value")] decimal? PropertyValue,
    [property: JsonPropertyName("ltv")] decimal? LoanToValue)
{
    /// <summary>The published shape of the core statistics.</summary>
    internal static DashboardStatsResponse From(DashboardStatistics statistics)
    {
        ArgumentNullException.ThrowIfNull(statistics);

        return new DashboardStatsResponse(
            statistics.TotalDebt,
            statistics.AverageInterestRate,
            statistics.PropertyValue,
            statistics.LoanToValue);
    }
}
