using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.UnitTests.Support.Examples;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing;

/// <summary>The approved spec's three worked examples, through the builder with no optional step.</summary>
public sealed class SpecExampleTests
{
    public static TheoryData<string> Examples => [.. SpecExample.All.Select(example => example.Name)];

    [Theory]
    [MemberData(nameof(Examples))]
    public void The_default_build_shows_the_examples_figures_exactly(string name)
    {
        var example = SpecExample.Named(name);

        var result = example.Builder().Build().Calculate();

        Assert.Equal(example.Figures, RefinancingFigures.Of(result));
    }
}
