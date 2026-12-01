namespace FinoboPlatform.Core.Modules.Person;

/// <summary>One consent type and the caller's current answer for it.</summary>
/// <param name="Granted">The latest recorded decision, or false for a type never decided.</param>
public sealed record ConsentDecision(ConsentType Type, bool Granted);
