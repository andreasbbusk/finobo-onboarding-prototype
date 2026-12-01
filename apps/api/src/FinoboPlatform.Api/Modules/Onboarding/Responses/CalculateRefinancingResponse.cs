using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using FinoboPlatform.Api.Modules.Calculators.Responses;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.Api.Modules.Onboarding.Responses;

/// <summary>What the caller's own figures come to, and the id of the case they were stored with.</summary>
public sealed record CalculateRefinancingResponse : RefinancingFiguresWithLoanCountsResponse
{
    [SetsRequiredMembers]
    private CalculateRefinancingResponse(StoredCase storedCase, IReadOnlyList<GoalKind> goals)
        : base(storedCase.Run.Figures, storedCase.Run.LoanCounts)
    {
        Persisted = storedCase.Run.Persisted;
        Goals = goals;
        CaseId = storedCase.Id;
    }

    /// <summary>
    /// Whether the run was stored with the case. False means the figures are correct but were not stored; the case
    /// itself was.
    /// </summary>
    [JsonPropertyName("persisted")]
    public required bool Persisted { get; init; }

    /// <summary>The kinds of the goals the request named, in its order. Their free text is not echoed.</summary>
    [JsonPropertyName("goals")]
    public required IReadOnlyList<GoalKind> Goals { get; init; }

    /// <summary>The case the calculation was stored as, claimable within the phone proof's lifetime. A bearer key: keep it out of logs.</summary>
    [JsonPropertyName("caseId")]
    public required Guid CaseId { get; init; }

    /// <summary>The published shape of a stored calculation.</summary>
    internal static CalculateRefinancingResponse From(StoredCase storedCase, IReadOnlyList<GoalKind> goals)
    {
        ArgumentNullException.ThrowIfNull(storedCase);

        return new CalculateRefinancingResponse(storedCase, goals);
    }
}
