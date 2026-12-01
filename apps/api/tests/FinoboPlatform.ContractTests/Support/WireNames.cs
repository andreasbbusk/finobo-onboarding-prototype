using System.Reflection;
using System.Text.Json.Serialization;

namespace FinoboPlatform.ContractTests.Support;

/// <summary>How a CLR property name becomes its published key, shared so the two contract guards cannot disagree.</summary>
internal static class WireNames
{
    /// <summary>The declared name, or the camelCase the web defaults apply.</summary>
    internal static string Of(PropertyInfo property)
    {
        ArgumentNullException.ThrowIfNull(property);

        return property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name
            ?? char.ToLowerInvariant(property.Name[0]) + property.Name[1..];
    }
}
