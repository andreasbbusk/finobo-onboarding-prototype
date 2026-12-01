using System.Reflection;
using FinoboPlatform.Core;

namespace FinoboPlatform.UnitTests.Support;

/// <summary>The request-scoped Core types an auth seam fills in through <c>Establish</c>, found by reflection so a new one is covered unedited.</summary>
internal static class WritableContexts
{
    /// <summary>Every public concrete Core type with a public instance <c>Establish</c>.</summary>
    internal static IReadOnlyList<Type> All { get; } =
    [
        .. typeof(CoreAssembly).Assembly
            .GetExportedTypes()
            .Where(type => !type.IsAbstract
                && type.GetMethods(BindingFlags.Public | BindingFlags.Instance).Any(method => method.Name == "Establish"))
            .OrderBy(type => type.Name, StringComparer.Ordinal),
    ];
}
