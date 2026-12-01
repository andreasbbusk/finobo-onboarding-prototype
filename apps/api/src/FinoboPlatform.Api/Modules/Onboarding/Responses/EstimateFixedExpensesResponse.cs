using System.Text.Json.Serialization;
using FinoboPlatform.Api.OpenApi.Document;
using FinoboPlatform.Core.Contracts;

namespace FinoboPlatform.Api.Modules.Onboarding.Responses;

// Limited as the calculation's fixedMonthlyExpenses, which a client prefills with it.

/// <summary>What a household like the one asked about typically spends on fixed bills.</summary>
/// <param name="FixedMonthlyExpenses">Fixed monthly expenses in whole kroner: insurance and other fixed bills, not the mortgage, subscriptions, food or savings.</param>
public sealed record EstimateFixedExpensesResponse(
    [property: JsonPropertyName("fixedMonthlyExpenses")]
    [property: MaxDecimals(DanishKroner.Decimals)]
    decimal FixedMonthlyExpenses);
