namespace FinoboPlatform.Core.Modules.Onboarding;

/// <summary>The landing URL's UTM parameters, each null when the URL did not carry it.</summary>
public sealed record UtmParameters(string? Source, string? Medium, string? Campaign, string? Term, string? Content);
