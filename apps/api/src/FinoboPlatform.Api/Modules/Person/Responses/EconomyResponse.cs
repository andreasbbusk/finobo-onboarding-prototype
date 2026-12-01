using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Api.OpenApi.Document;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.Api.Modules.Person.Responses;

// Read and write share one precision: each figure carries the limit of the EconomyWrite field that writes it.

/// <summary>
/// One adult's current income. Figures are never null. Published nested on a household
/// member and as <c>GET /person/{id}/economy</c>. History is a separate
/// <c>GET /person/{id}/economy/history</c>.
/// </summary>
/// <param name="GrossIncomeMonthly">Gross monthly income in kroner. The latest figure.</param>
/// <param name="NetIncomeMonthly">Net monthly income in kroner. Never above the gross figure.</param>
public sealed record EconomyResponse(
    [property: JsonPropertyName("gross_income_monthly")]
    [property: Range(0, PersonFieldRules.MaxIncomeMonthlyDkk)]
    [property: MaxDecimals(DanishKroner.Decimals)]
    decimal GrossIncomeMonthly,
    [property: JsonPropertyName("net_income_monthly")]
    [property: Range(0, PersonFieldRules.MaxIncomeMonthlyDkk)]
    [property: MaxDecimals(DanishKroner.Decimals)]
    decimal NetIncomeMonthly)
{
    /// <summary>The published current pair.</summary>
    internal static EconomyResponse From(CurrentIncome economy)
    {
        ArgumentNullException.ThrowIfNull(economy);

        return new EconomyResponse(economy.GrossIncomeMonthly, economy.NetIncomeMonthly);
    }
}
