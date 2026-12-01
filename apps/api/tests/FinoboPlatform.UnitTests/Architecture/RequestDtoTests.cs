using FinoboPlatform.UnitTests.Support;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace FinoboPlatform.UnitTests.Architecture;

/// <summary>
/// Every type under <c>Modules/*/Requests/</c> is <c>public</c>: the validation source generator skips a
/// non-public one with no diagnostic. Rule 3 in <c>src/FinoboPlatform.Api/AGENTS.md</c>.
/// </summary>
public sealed class RequestDtoTests
{
    [Fact]
    public void Every_request_type_is_public()
    {
        var requestFiles = ApiSourceTree.CSharpSources().Where(file => IsRequestFile(file.RelativePath)).ToList();

        var hidden = requestFiles
            .SelectMany(file => CSharpSyntaxTree
                .ParseText(file.Source)
                .GetRoot()
                .DescendantNodes()
                .OfType<BaseTypeDeclarationSyntax>()
                .Where(type => !type.Modifiers.Any(SyntaxKind.PublicKeyword))
                .Select(type => $"{file.RelativePath}: {type.Identifier.ValueText}"))
            .ToList();

        // The positive half shows the folder match finds the DTOs, so the empty half is not vacuous.
        Assert.NotEmpty(requestFiles);
        Assert.True(hidden.Count == 0, "Non-public request types:\n" + string.Join("\n", hidden));
    }

    // src/FinoboPlatform.Api/Modules/<Module>/Requests/...
    private static bool IsRequestFile(string relativePath)
    {
        var segments = ApiSourceTree.Segments(relativePath);

        return segments.Length > 5
            && segments[0] == "src"
            && segments[1] == "FinoboPlatform.Api"
            && segments[2] == "Modules"
            && segments[4] == "Requests";
    }
}
