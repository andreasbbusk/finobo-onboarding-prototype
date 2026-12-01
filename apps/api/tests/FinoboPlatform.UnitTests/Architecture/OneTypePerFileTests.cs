using FinoboPlatform.UnitTests.Support;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace FinoboPlatform.UnitTests.Architecture;

/// <summary>
/// One top-level type per <c>.cs</c> file, so a file is never a bag of sibling types.
/// See <c>docs/conventions/code-principles-csharp.md</c>.
/// </summary>
public sealed class OneTypePerFileTests
{
    // The RLS matrix files keep their column delegates beside the table they type:
    // tests/FinoboPlatform.IntegrationTests/Persistence/AGENTS.md.
    private static readonly string[] CarvedOut =
    [
        "tests/FinoboPlatform.IntegrationTests/Persistence/PolicyMatrix.cs",
        "tests/FinoboPlatform.IntegrationTests/Persistence/PolicylessTables.cs",
        "tests/FinoboPlatform.IntegrationTests/Persistence/PersonColumnGrants.cs",
        "tests/FinoboPlatform.IntegrationTests/Persistence/Rpc/RpcGrantMatrix.cs",
    ];

    [Fact]
    public void Each_file_declares_at_most_one_top_level_type()
    {
        var bags = ApiSourceTree.CSharpSources()
            .Where(file => !IsGenerated(file.RelativePath) && !IsCarvedOut(file.RelativePath))
            .Select(file => (file.RelativePath, Names: TopLevelTypeNames(file.Source)))
            .Where(file => file.Names.Count > 1)
            .Select(file => $"{file.RelativePath}: {string.Join(", ", file.Names)}")
            .ToList();

        Assert.True(bags.Count == 0, "Files with more than one top-level type:\n" + string.Join("\n", bags));
    }

    [Fact]
    public void The_carve_outs_still_exist()
    {
        var paths = ApiSourceTree.CSharpSources().Select(file => Normalized(file.RelativePath)).ToHashSet(StringComparer.Ordinal);

        Assert.All(CarvedOut, path => Assert.Contains(path, paths));
    }

    // Distinct names, so generic-arity siblings (RecordingLogger and RecordingLogger<T>) and partial halves count once.
    private static List<string> TopLevelTypeNames(string source) =>
        [.. CSharpSyntaxTree
            .ParseText(source)
            .GetRoot()
            .DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .Select(TypeName)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)];

    private static string? TypeName(SyntaxNode node) => node switch
    {
        BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
        DelegateDeclarationSyntax @delegate => @delegate.Identifier.ValueText,
        _ => null,
    };

    // EF Core's scaffold and the schema runner's output are regenerated, never hand-shaped.
    private static bool IsGenerated(string relativePath)
    {
        var segments = ApiSourceTree.Segments(relativePath);

        return segments.Contains("Migrations", StringComparer.Ordinal)
            || (segments.Contains("Persistence", StringComparer.Ordinal) && segments.Contains("Entities", StringComparer.Ordinal))
            || segments[^1] == "PlatformDbContext.cs";
    }

    private static bool IsCarvedOut(string relativePath) =>
        CarvedOut.Contains(Normalized(relativePath), StringComparer.Ordinal);

    private static string Normalized(string relativePath) => relativePath.Replace('\\', '/');
}
