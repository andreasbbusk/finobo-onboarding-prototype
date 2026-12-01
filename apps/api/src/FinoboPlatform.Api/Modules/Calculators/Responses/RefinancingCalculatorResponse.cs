using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Calculators;

namespace FinoboPlatform.Api.Modules.Calculators.Responses;

/// <summary>What the run concluded, and whether it was stored.</summary>
public sealed record RefinancingCalculatorResponse : RefinancingFiguresWithLoanCountsResponse
{
    [SetsRequiredMembers]
    private RefinancingCalculatorResponse(RefinancingCalculatorRun run)
        : base(run.Figures, run.LoanCounts)
    {
        Persisted = run.Persisted;
    }

    /// <summary>
    /// Whether the run was stored for the person. False means the figures are correct but were not stored;
    /// no route serves a stored run back.
    /// </summary>
    [JsonPropertyName("persisted")]
    public required bool Persisted { get; init; }

    /// <summary>The published shape of a refinancing calculator run.</summary>
    internal static RefinancingCalculatorResponse From(RefinancingCalculatorRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return new RefinancingCalculatorResponse(run);
    }
}
