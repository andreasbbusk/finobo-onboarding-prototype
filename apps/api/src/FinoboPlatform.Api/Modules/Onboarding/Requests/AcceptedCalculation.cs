using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

/// <summary>The calculation the caller accepted, echoed back by the client that was shown it.</summary>
public sealed class AcceptedCalculation
{
    /// <summary>Kroner saved per month.</summary>
    [JsonPropertyName("monthlySavings")]
    public required decimal MonthlySavings { get; set; }

    /// <summary>Kroner saved per year.</summary>
    [JsonPropertyName("yearlySavings")]
    public required decimal YearlySavings { get; set; }

    /// <summary>Kroner taken off the principal.</summary>
    [JsonPropertyName("debtReduction")]
    public required decimal DebtReduction { get; set; }

    /// <summary>Kroner of equity released.</summary>
    [JsonPropertyName("freeEquity")]
    public required decimal FreeEquity { get; set; }

    /// <summary>Total monthly payment after the refinancing, in kroner.</summary>
    [JsonPropertyName("newMonthlyPayment")]
    public required decimal NewMonthlyPayment { get; set; }
}
