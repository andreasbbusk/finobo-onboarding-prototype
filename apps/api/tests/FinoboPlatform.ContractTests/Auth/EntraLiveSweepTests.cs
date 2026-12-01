using FinoboPlatform.ContractTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.ContractTests.Auth;

/// <summary>The age rule that keeps the live cleanup sweep off a running test's account.</summary>
public sealed class EntraLiveSweepTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 11, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void An_account_older_than_the_bound_is_swept()
    {
        Assert.True(LiveDirectory.LeftBehind(Now - LiveDirectory.StaleAfter, Now));
        Assert.True(LiveDirectory.LeftBehind(Now - TimeSpan.FromDays(1), Now));
    }

    [Fact]
    public void An_account_younger_than_the_bound_is_left_alone()
    {
        Assert.False(LiveDirectory.LeftBehind(Now, Now));
        Assert.False(LiveDirectory.LeftBehind(Now - TimeSpan.FromMinutes(30), Now));
        Assert.False(LiveDirectory.LeftBehind(Now - LiveDirectory.StaleAfter + TimeSpan.FromTicks(1), Now));
    }

    // Graph returns `createdDateTime` only when selected.
    [Fact]
    public void An_account_whose_creation_time_is_unknown_is_left_alone()
    {
        Assert.False(LiveDirectory.LeftBehind(createdAt: null, Now));
    }

    // A literal, because the tests above read the bound they check.
    [Fact]
    public void The_bound_is_one_hour()
    {
        Assert.Equal(TimeSpan.FromHours(1), LiveDirectory.StaleAfter);
    }
}
