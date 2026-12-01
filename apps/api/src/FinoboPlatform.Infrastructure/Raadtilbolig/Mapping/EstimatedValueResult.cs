namespace FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;

/// <summary>An estimated value and the rung of the ladder it came from.</summary>
/// <param name="Value">Kroner, rounded to whole, or null when no signal was available.</param>
/// <param name="Signal">Which rung, or null alongside a null value.</param>
internal readonly record struct EstimatedValueResult(decimal? Value, ValueSignal? Signal);
