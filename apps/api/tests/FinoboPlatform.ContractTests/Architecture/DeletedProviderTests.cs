using System.Reflection;
using FinoboPlatform.Core;
using FinoboPlatform.Email;
using FinoboPlatform.EntraMailRouter;
using FinoboPlatform.Infrastructure;
using Xunit;

namespace FinoboPlatform.ContractTests.Architecture;

/// <summary>The deleted auth provider, absent from the shipping assemblies; a deletion takes its own tests with it.</summary>
public sealed class DeletedProviderTests
{
    private const string Deleted = "GoTrue";

    private static readonly Assembly[] Shipping =
    [
        typeof(Program).Assembly,
        typeof(EntraMailRouterStartup).Assembly,
        typeof(CoreAssembly).Assembly,
        typeof(EmailAssembly).Assembly,
        typeof(InfrastructureAssembly).Assembly,
    ];

    [Fact]
    public void No_shipping_assembly_declares_or_references_the_deleted_provider() =>
        Assert.Empty(Traces());

    /// <summary>Every declared type and referenced assembly that names it.</summary>
    /// <returns>The matching names, ordered.</returns>
    private static IReadOnlyList<string> Traces() =>
        [
            .. Shipping
                .SelectMany(assembly => Declared(assembly).Concat(Referenced(assembly)))
                .Order(StringComparer.Ordinal),
        ];

    private static IEnumerable<string> Declared(Assembly assembly) =>
        assembly
            .GetTypes()
            .Where(type => Names(type).Contains(Deleted, StringComparison.Ordinal))
            .Select(type => $"{assembly.GetName().Name}: {type.FullName ?? type.Name}");

    private static IEnumerable<string> Referenced(Assembly assembly) =>
        assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => name.Contains(Deleted, StringComparison.Ordinal))
            .Select(name => $"{assembly.GetName().Name}: -> {name}");

    private static string Names(Type type) => $"{type.Namespace}.{type.Name}";
}
