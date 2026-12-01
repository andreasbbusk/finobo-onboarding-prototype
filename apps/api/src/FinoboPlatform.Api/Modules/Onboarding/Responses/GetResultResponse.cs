using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Onboarding.Recall;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.Api.Modules.Onboarding.Responses;

/// <summary>The caller's own stored calculator result, and their goals.</summary>
/// <param name="Result">
/// Their newest stored run, or null where no run of theirs was stored. A caller with no person row
/// at all gets a 404 instead.
/// </param>
/// <param name="Goals">Their goal kinds in the purpose step's order, also where <c>result</c> is null.</param>
public sealed record GetResultResponse(
    [property: JsonPropertyName("result")] CalculatorResult? Result,
    [property: JsonPropertyName("goals")] IReadOnlyList<GoalKind> Goals)
{
    /// <summary>The published shape of the caller's stored result and goals.</summary>
    internal static GetResultResponse From(OnboardingRecall recall) =>
        new(recall.Figures is null ? null : CalculatorResult.From(recall.Figures), recall.Goals);
}
