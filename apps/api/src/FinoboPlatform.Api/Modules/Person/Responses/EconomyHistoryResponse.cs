using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.Api.Modules.Person.Responses;

/// <summary>
/// Every recorded income figure for one adult, oldest first. The last element of
/// each array is current. A graph reads only these arrays.
/// </summary>
/// <param name="GrossIncomeHistory">Every recorded gross figure, oldest first. Last element is current.</param>
/// <param name="NetIncomeHistory">Every recorded net figure, oldest first. Last element is current.</param>
public sealed record EconomyHistoryResponse(
    [property: JsonPropertyName("gross_income_history")]
    [property: MinLength(1)]
    IReadOnlyList<decimal> GrossIncomeHistory,
    [property: JsonPropertyName("net_income_history")]
    [property: MinLength(1)]
    IReadOnlyList<decimal> NetIncomeHistory)
{
    /// <summary>The published histories of a core economy snapshot.</summary>
    internal static EconomyHistoryResponse From(EconomySnapshot economy)
    {
        ArgumentNullException.ThrowIfNull(economy);

        return new EconomyHistoryResponse(economy.GrossIncomeHistory, economy.NetIncomeHistory);
    }
}
