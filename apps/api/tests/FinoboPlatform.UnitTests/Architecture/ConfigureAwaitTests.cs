using FinoboPlatform.UnitTests.Support;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace FinoboPlatform.UnitTests.Architecture;

/// <summary>
/// Keeps <c>ConfigureAwait</c> out of the solution: ASP.NET Core has no
/// <c>SynchronizationContext</c>, so the call is noise.
/// </summary>
public sealed class ConfigureAwaitTests
{
    [Fact]
    public void No_source_calls_configure_await()
    {
        var hits = ApiSourceTree.CSharpSources()
            .SelectMany(ConfigureAwaitInvocations)
            .ToList();

        Assert.True(hits.Count == 0, "ConfigureAwait leftovers:\n" + string.Join("\n", hits));
    }

    private static IEnumerable<string> ConfigureAwaitInvocations(CSharpSource file) =>
        CSharpSyntaxTree
            .ParseText(file.Source)
            .GetRoot()
            .DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(invocation =>
                invocation.Expression is MemberAccessExpressionSyntax member
                && member.Name.Identifier.ValueText == "ConfigureAwait")
            .Select(invocation =>
                $"{file.RelativePath}:{invocation.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
}
