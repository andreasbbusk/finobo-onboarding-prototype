using FinoboPlatform.UnitTests.Support;
using Xunit;

namespace FinoboPlatform.UnitTests.Architecture;

/// <summary>
/// A <c>#pragma warning disable</c> carries its reason in a <c>//</c> comment on the same line or the line above,
/// because warnings are errors and a silent suppression reads as a shortcut.
/// </summary>
public sealed class PragmaReasonTests
{
    [Fact]
    public void Every_warning_suppression_states_its_reason()
    {
        var bare = ApiSourceTree.CSharpSources()
            .SelectMany(UnexplainedSuppressions)
            .ToList();

        Assert.True(bare.Count == 0, "#pragma warning disable without a reason:\n" + string.Join("\n", bare));
    }

    private static IEnumerable<string> UnexplainedSuppressions(CSharpSource file)
    {
        var lines = file.Source.Split('\n');

        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].Trim();
            if (!line.StartsWith("#pragma warning disable", StringComparison.Ordinal))
            {
                continue;
            }

            var sameLine = line.Contains("//", StringComparison.Ordinal);
            var lineAbove = index > 0 ? lines[index - 1].Trim() : string.Empty;
            // A /// line is the member's doc comment, not the suppression's reason.
            var commentAbove = lineAbove.StartsWith("//", StringComparison.Ordinal)
                && !lineAbove.StartsWith("///", StringComparison.Ordinal);

            if (!sameLine && !commentAbove)
            {
                yield return $"{file.RelativePath}:{index + 1}";
            }
        }
    }
}
