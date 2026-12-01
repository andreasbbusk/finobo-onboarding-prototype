using System.Diagnostics.CodeAnalysis;
using FinoboPlatform.Api.Modules.Calculators.Responses;
using FinoboPlatform.Core.Modules.Calculators;

namespace FinoboPlatform.Api.Modules.Onboarding.Responses;

/// <summary>The figures a stored calculator run showed.</summary>
public sealed record CalculatorResult : RefinancingFiguresResponse
{
    [SetsRequiredMembers]
    private CalculatorResult(RefinancingFigures figures)
        : base(figures)
    {
    }

    /// <summary>The published shape of a stored run's figures.</summary>
    internal static CalculatorResult From(RefinancingFigures figures) => new(figures);
}
