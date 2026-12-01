using System.Collections.Frozen;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;

/// <summary>The nine property types the provider publishes, and their Danish labels.</summary>
internal static class PropertyTypes
{
    private static readonly FrozenDictionary<string, string> Labels =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["house"] = "Villa",
            ["owner_apartment"] = "Ejerlejlighed",
            ["vacation_home"] = "Fritidsbolig",
            ["terraced_house"] = "Rækkehus",
            ["housing_cooperative"] = "Andelsbolig",
            ["public_housing"] = "Almen bolig",
            ["plot"] = "Grund",
            ["building_on_leased_plot"] = "Bygning på lejet grund",
            ["building"] = "Bygning",
        }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>The provider's property type, where this build knows it.</summary>
    /// <returns><paramref name="type"/>, or <c>null</c> where this build does not know it.</returns>
    // The label and the raw value in the blob must degrade together, so narrowing happens at each read
    // site rather than at deserialization; a new type then cannot fail autocomplete.
    internal static string? Known(string? type) =>
        type is not null && Labels.ContainsKey(type) ? type : null;

    /// <summary>The Danish label for a property type.</summary>
    /// <returns>The label, or <c>null</c> where this build does not know the type.</returns>
    internal static string? Label(string? type) =>
        type is not null && Labels.TryGetValue(type, out var label) ? label : null;
}
