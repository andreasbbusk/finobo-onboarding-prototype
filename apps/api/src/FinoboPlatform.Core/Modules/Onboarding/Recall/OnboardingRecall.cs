using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.Core.Modules.Onboarding.Recall;

/// <summary>The recall for a caller who has a person row: what their newest onboarding run showed, and their goals.</summary>
/// <param name="Figures">The run's figures, or null where the person has no onboarding run.</param>
/// <param name="Goals">The kinds of their goals, in <see cref="GoalKind"/> order; empty where they recorded none.</param>
public sealed record OnboardingRecall(RefinancingFigures? Figures, IReadOnlyList<GoalKind> Goals);
