using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

/// <summary>One thing the caller wants Finobo's help with.</summary>
public sealed class GoalInput : IValidatableObject
{
    private const string FreeTextOnOtherOnly = "freeText is required where kind is other, and refused on every other kind";

    private const string DuplicateKind = "goals takes each kind at most once";

    // A string, not GoalKind: enum binding also takes numbers and comma lists of names.
    /// <summary>Which goal.</summary>
    [JsonPropertyName("kind")]
    [Required]
    [AllowedValues(
        GoalKinds.Renovation,
        GoalKinds.Investing,
        GoalKinds.Room,
        GoalKinds.Purchase,
        GoalKinds.Overview,
        GoalKinds.Move,
        GoalKinds.Other)]
    public required string Kind { get; set; }

    /// <summary>
    /// The caller's own words, at most 2,000 characters. Required where the kind is <c>other</c>, refused on any other kind.
    /// </summary>
    [JsonPropertyName("freeText")]
    [MaxLength(LeadFieldLengths.GoalFreeText)]
    public string FreeText { get; set; } = null!;

    /// <summary>The rule the published schema cannot carry: free text on <c>other</c>, and only there.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var freeTextFits = Kind == GoalKinds.Other ? !string.IsNullOrWhiteSpace(FreeText) : FreeText is null;

        if (!freeTextFits)
        {
            yield return new ValidationResult(FreeTextOnOtherOnly, [nameof(FreeText)]);
        }
    }

    /// <summary>Refuses <paramref name="goals"/> that name a kind twice.</summary>
    internal static IEnumerable<ValidationResult> ValidateDistinctKinds(IReadOnlyList<GoalInput> goals, string member) =>
        goals.DistinctBy(goal => goal.Kind).Count() < goals.Count
            ? [new ValidationResult(DuplicateKind, [member])]
            : [];

    /// <summary>The goal as the domain is told about it.</summary>
    internal OnboardingGoal ToGoal() => new(GoalKinds.Parse(Kind), FreeText);
}
