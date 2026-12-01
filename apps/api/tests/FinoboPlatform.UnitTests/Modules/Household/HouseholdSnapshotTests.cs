using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Person;
using Xunit;
// The test namespace ends in Household, so the Core type cannot be named bare (CS0118).
using HouseholdRecord = FinoboPlatform.Core.Modules.Household.Household;

namespace FinoboPlatform.UnitTests.Modules.Household;

/// <summary>
/// Age, seniority and the eighteen-or-above flag from a stored row: dates relative to
/// today, the same day <see cref="HouseholdSnapshot.Of"/> reads. Mapping of names and flags
/// is pinned by the stored HTTP body.
/// </summary>
public sealed class HouseholdSnapshotTests
{
    private static readonly Guid HouseholdId = Guid.NewGuid();

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact]
    public void A_null_date_answers_null_and_a_child_is_not_eighteen_or_above()
    {
        var adult = AdultOf(dateOfBirth: null, hiredOn: null);

        Assert.Null(adult.Age);
        Assert.Null(adult.SeniorityYears);

        var child = ChildOf(dateOfBirth: null);

        Assert.Null(child.Age);
        Assert.False(child.IsEighteenOrAbove);
    }

    [Theory]
    [InlineData(0, 30)]
    [InlineData(1, 29)]
    [InlineData(-1, 30)]
    public void Counts_whole_years_from_a_date(int dayShift, int expectedAge) => Assert.Equal(expectedAge, AdultOf(Today.AddYears(-30).AddDays(dayShift)).Age);

    [Fact]
    public void Seniority_is_the_same_count_from_hired_on() => Assert.Equal(5, AdultOf(dateOfBirth: null, hiredOn: Today.AddYears(-5)).SeniorityYears);

    [Fact]
    public void A_child_is_eighteen_or_above_from_the_eighteenth_birthday()
    {
        Assert.False(ChildOf(Today.AddYears(-PersonFieldRules.AdultAgeYears).AddDays(1)).IsEighteenOrAbove);
        Assert.True(ChildOf(Today.AddYears(-PersonFieldRules.AdultAgeYears)).IsEighteenOrAbove);
    }

    [Fact]
    public void Splits_members_into_adults_and_children()
    {
        var household = new HouseholdRecord(
            HouseholdId,
            [
                Row(Today.AddYears(-30), hiredOn: null, isChild: false),
                Row(Today.AddYears(-10), hiredOn: null, isChild: true),
            ]);

        var snapshot = HouseholdSnapshot.Of(household);

        Assert.Single(snapshot.Adults);
        Assert.Single(snapshot.Children);
        Assert.Null(snapshot.Adults[0].Economy);
        Assert.Null(snapshot.Children[0].Economy);
    }

    [Fact]
    public void Carries_economy_from_the_row()
    {
        var economy = new CurrentIncome(45_000m, 28_000m);
        var household = new HouseholdRecord(
            HouseholdId,
            [Row(Today.AddYears(-30), hiredOn: null, isChild: false, economy)]);

        Assert.Equal(economy, Assert.Single(HouseholdSnapshot.Of(household).Adults).Economy);
    }

    private static HouseholdPersonSnapshot AdultOf(DateOnly? dateOfBirth, DateOnly? hiredOn = null)
    {
        var household = new HouseholdRecord(HouseholdId, [Row(dateOfBirth, hiredOn, isChild: false)]);

        return Assert.Single(HouseholdSnapshot.Of(household).Adults);
    }

    private static HouseholdPersonSnapshot ChildOf(DateOnly? dateOfBirth)
    {
        var household = new HouseholdRecord(HouseholdId, [Row(dateOfBirth, hiredOn: null, isChild: true)]);

        return Assert.Single(HouseholdSnapshot.Of(household).Children);
    }

    private static HouseholdMemberRow Row(
        DateOnly? dateOfBirth,
        DateOnly? hiredOn,
        bool isChild,
        CurrentIncome? economy = null) =>
        new(
            Guid.NewGuid(),
            FirstName: null,
            LastName: null,
            dateOfBirth,
            JobTitle: null,
            hiredOn,
            Email: null,
            Phone: null,
            HasLogin: false,
            IsSelf: false,
            isChild,
            IsPartTime: false,
            economy);
}
