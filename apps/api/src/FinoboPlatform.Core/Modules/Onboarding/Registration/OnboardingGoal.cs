namespace FinoboPlatform.Core.Modules.Onboarding.Registration;

/// <summary>One thing the caller wants Finobo's help with.</summary>
/// <param name="FreeText">Their own words, where the kind is <c>other</c>.</param>
public sealed record OnboardingGoal(GoalKind Kind, string? FreeText);
