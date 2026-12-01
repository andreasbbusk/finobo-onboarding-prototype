namespace FinoboPlatform.Core.Modules.Onboarding;

/// <summary>What the analytics event keeps of the initial lead on <c>POST /onboarding/lead</c>.</summary>
/// <param name="HasAttribution">Whether the payload carried at least one attribution field.</param>
/// <param name="Utm">The first-touch campaign the payload carried, if any.</param>
public sealed record InitialLead(bool HasAttribution, UtmParameters? Utm = null);
