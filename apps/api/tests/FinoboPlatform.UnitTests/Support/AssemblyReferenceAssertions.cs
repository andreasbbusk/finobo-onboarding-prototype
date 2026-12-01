using System.Reflection;

namespace FinoboPlatform.UnitTests.Support;

/// <summary>
/// Asserts on an assembly's direct reference set. Direct references are the ones
/// a forbidden <c>using</c> creates, which is what the layering rules are about.
/// </summary>
internal static class AssemblyReferenceAssertions
{
    /// <summary>The assembly's direct references that start with one of the prefixes.</summary>
    /// <returns>The matching names, ordered; empty when none match.</returns>
    internal static IReadOnlyList<string> ReferencesMatching(
        Assembly assembly,
        IReadOnlyList<string> prefixes) =>
        [.. ReferenceNames(assembly).Where(name => StartsWithAny(name, prefixes))];

    /// <summary>The assembly's direct references that start with none of the prefixes.</summary>
    /// <returns>The other names, ordered; empty when every reference matches.</returns>
    internal static IReadOnlyList<string> ReferencesOutside(
        Assembly assembly,
        IReadOnlyList<string> prefixes) =>
        [.. ReferenceNames(assembly).Where(name => !StartsWithAny(name, prefixes))];

    private static IEnumerable<string> ReferenceNames(Assembly assembly) =>
        assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Order(StringComparer.Ordinal);

    private static bool StartsWithAny(string name, IReadOnlyList<string> prefixes) =>
        prefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));
}
