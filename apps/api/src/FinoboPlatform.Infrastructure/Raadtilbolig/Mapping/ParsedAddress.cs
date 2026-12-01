namespace FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;

/// <summary>One address, split into the three parts the contract publishes.</summary>
/// <param name="Street">Street and house number, including any letter or floor.</param>
/// <param name="ZipCode">Danish postcode.</param>
internal readonly record struct ParsedAddress(string Street, int ZipCode, string City);
