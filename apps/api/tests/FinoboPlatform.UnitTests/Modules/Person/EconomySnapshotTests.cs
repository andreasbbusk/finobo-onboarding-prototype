using FinoboPlatform.Core.Modules.Person;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Person;

/// <summary>Current income is the last recorded pair; empty histories mean no economy.</summary>
public sealed class EconomySnapshotTests
{
    private static readonly DateTimeOffset WrittenAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Empty_histories_are_no_economy() =>
        Assert.Null(EconomySnapshot.Of([], []));

    [Fact]
    public void Current_is_the_last_recorded_pair()
    {
        var economy = EconomySnapshot.Of([40_000m, 45_000m], [25_000m, 28_000m]);

        Assert.NotNull(economy);
        Assert.Equal(45_000m, economy.GrossIncomeMonthly);
        Assert.Equal(28_000m, economy.NetIncomeMonthly);
        Assert.Equal([40_000m, 45_000m], economy.GrossIncomeHistory);
        Assert.Equal([25_000m, 28_000m], economy.NetIncomeHistory);
    }

    [Fact]
    public void Histories_must_be_the_same_length() =>
        Assert.Throws<ArgumentException>(() => EconomySnapshot.Of([40_000m], [25_000m, 28_000m]));

    [Fact]
    public void Identical_figures_leave_the_row_even_after_the_window() =>
        Assert.Equal(
            EconomySnapshot.Correction.Same,
            At(40_000m, 25_000m, 40_000m, 25_000m, PersonFieldRules.IncomeCorrectionWindow + TimeSpan.FromDays(1)));

    [Fact]
    public void A_different_pair_inside_the_window_rewrites_the_latest_row() =>
        Assert.Equal(
            EconomySnapshot.Correction.Rewrite,
            At(0m, 0m, 40_000m, 25_000m, TimeSpan.FromDays(1)));

    [Fact]
    public void The_window_includes_its_last_instant() =>
        Assert.Equal(
            EconomySnapshot.Correction.Rewrite,
            At(0m, 0m, 40_000m, 25_000m, PersonFieldRules.IncomeCorrectionWindow));

    [Fact]
    public void A_different_pair_after_the_window_appends_a_row() =>
        Assert.Equal(
            EconomySnapshot.Correction.Append,
            At(40_000m, 25_000m, 45_000m, 28_000m, PersonFieldRules.IncomeCorrectionWindow + TimeSpan.FromTicks(1)));

    private static EconomySnapshot.Correction At(
        decimal currentGross,
        decimal currentNet,
        decimal nextGross,
        decimal nextNet,
        TimeSpan age) =>
        EconomySnapshot.CorrectionOf(currentGross, currentNet, WrittenAt, nextGross, nextNet, WrittenAt + age);
}
