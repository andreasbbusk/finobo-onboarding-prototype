using FinoboPlatform.Api.Modules.Onboarding;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Onboarding;

/// <summary>The unclaimed case purge against real Postgres: what it deletes, and what it must leave.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class UnclaimedCasePurgeTests(PlatformDatabaseFixture database)
{
    private static readonly TimeSpan PastRetention = UnclaimedCasePurge.Retention + TimeSpan.FromDays(1);

    private static readonly TimeSpan InsideRetention = UnclaimedCasePurge.Retention - TimeSpan.FromDays(1);

    /// <summary>Everything <see cref="CaseAsync"/> seeds.</summary>
    private static readonly CaseRows EverySeededRow =
        new(People: 1, Properties: 1, Valuations: 1, Loans: 2, Goals: 1, Runs: 1, Households: 1, Placeholders: 2, Incomes: 2);

    private static readonly CaseRows NoRow =
        new(People: 0, Properties: 0, Valuations: 0, Loans: 0, Goals: 0, Runs: 0, Households: 0, Placeholders: 0, Incomes: 0);

    // Bounds the wait for the purge a starting API runs, so one that never comes fails instead of hanging.
    private static readonly TimeSpan StartPurgeTimeout = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Deletes_a_case_past_retention_with_its_property_valuation_loans_goal_run_household_placeholders_and_incomes()
    {
        // The purge spans the shared database and this suite runs serially, so after clearing it first the count covers this case alone.
        await PurgeAsync();
        var expiredCase = await CaseAsync(PastRetention);

        var purgedCount = await PurgeAsync();

        Assert.Equal(1, purgedCount);
        Assert.Equal(NoRow, await RowsAsync(expiredCase));
    }

    [Fact]
    public async Task The_api_purges_when_it_starts()
    {
        var expiredCase = await CaseAsync(PastRetention);

        await using var host = await LiveOnboardingHost.StartAsync(database);

        Assert.Equal(NoRow, await RowsOncePurgedAsync(expiredCase));
    }

    [Fact]
    public async Task Keeps_a_case_inside_retention_one_with_a_login_one_completed_and_one_never_claimable()
    {
        var caseWithLogin = await CaseAsync(PastRetention);
        await database.RunAsServiceRole(services => services.Context().Database.ExecuteSqlAsync(
            $"update platform.person set auth_user_id = {Guid.NewGuid()} where id = {caseWithLogin.PersonId}",
            Cancellation));
        var completedCase = await CaseAsync(PastRetention);
        await database.CompleteOnboardingAsync(completedCase.PersonId, Cancellation);
        SeededCase[] keptCases = [await CaseAsync(InsideRetention), caseWithLogin, completedCase, await CaseAsync(claimExpiredAgo: null)];

        await PurgeAsync();

        var rows = new List<CaseRows>();
        foreach (var keptCase in keptCases)
        {
            rows.Add(await RowsAsync(keptCase));
        }

        Assert.Equal(Enumerable.Repeat(EverySeededRow, keptCases.Length), rows);
    }

    [Fact]
    public async Task Keeps_the_property_and_valuation_another_person_also_owns()
    {
        var expiredCase = await CaseAsync(PastRetention);
        var coOwnerId = await database.NewUnlinkedPersonAsync(Cancellation);
        await database.RunAsServiceRole(services => services.Context().Database.ExecuteSqlAsync(
            $"insert into platform.property_person (property_id, person_id) values ({expiredCase.PropertyId}, {coOwnerId})",
            Cancellation));

        await PurgeAsync();

        Assert.Equal(NoRow with { Properties = 1, Valuations = 1 }, await RowsAsync(expiredCase));
    }

    [Fact]
    public async Task Keeps_the_household_and_its_members_when_another_member_has_a_login()
    {
        var expiredCase = await CaseAsync(PastRetention);
        await database.RunAsServiceRole(services => services.Context().Database.ExecuteSqlAsync(
            $"""
            update platform.person set auth_user_id = {Guid.NewGuid()}
            where household_id = {expiredCase.HouseholdId} and id <> {expiredCase.PersonId} and not is_child
            """,
            Cancellation));

        await PurgeAsync();

        Assert.Equal(NoRow with { Households = 1, Placeholders = 2, Incomes = 1 }, await RowsAsync(expiredCase));
    }

    /// <summary>
    /// A case on a person with no login or contact in a household of two adults and a child with a bank, fixed expenses
    /// and both salaries, as the calculation stores it, whose claim expired <paramref name="claimExpiredAgo"/> ago; never
    /// claimable where that is null.
    /// </summary>
    private async Task<SeededCase> CaseAsync(TimeSpan? claimExpiredAgo)
    {
        var personId = await database.InScopeAsync<IPersonProvisioner, Guid>(provisioner => provisioner.CreateAsync(
            new UnclaimedPerson(new PersonContact(Email: null, Phone: null), ClaimExpiresAt: DateTimeOffset.UtcNow - claimExpiredAgo),
            Cancellation));
        var mortgageLoanId = Guid.NewGuid();
        var bankLoanId = Guid.NewGuid();

        var propertyId = await database.QueryAsServiceRole(async services =>
        {
            await PlatformSeeding.SeedCalculatorRunAsync(services, personId, Cancellation);

            return await PlatformSeeding.SeedOnboardingAsync(services, personId, mortgageLoanId, bankLoanId, Cancellation);
        });
        var householdId = await database.InScopeAsync<IHouseholdRepository, Guid>(households => households.CreateAsync(
            personId,
            adults: 2,
            children: 1,
            new HouseholdEconomy(
                "Sparekassen Sjælland-Fyn", 12_500m, MonthlySalary.FromGross(35_000m), MonthlySalary.FromGross(19_600m)),
            Cancellation));
        var placeholderIds = await database.QueryAsServiceRole(services => services.Context().People
            .Where(member => member.HouseholdId == householdId && member.Id != personId)
            .Select(member => member.Id)
            .ToListAsync(Cancellation));

        return new SeededCase(personId, propertyId, mortgageLoanId, bankLoanId, householdId, placeholderIds);
    }

    private Task<int> PurgeAsync() =>
        database.InScopeAsync<IOnboardingRepository, int>(repository => repository.DeleteUnclaimedCasesAsync(
            DateTimeOffset.UtcNow - UnclaimedCasePurge.Retention,
            Cancellation));

    /// <summary>The case's rows once the person is gone or the wait runs out; one transaction deletes them all.</summary>
    private async Task<CaseRows> RowsOncePurgedAsync(SeededCase seededCase)
    {
        var deadline = DateTimeOffset.UtcNow + StartPurgeTimeout;
        var rows = await RowsAsync(seededCase);

        while (rows.People > 0 && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(PollInterval, Cancellation);
            rows = await RowsAsync(seededCase);
        }

        return rows;
    }

    private Task<CaseRows> RowsAsync(SeededCase seededCase) =>
        database.QueryAsServiceRole(async services =>
        {
            var context = services.Context();

            return new CaseRows(
                await context.People.CountAsync(person => person.Id == seededCase.PersonId, Cancellation),
                await context.Properties.CountAsync(property => property.Id == seededCase.PropertyId, Cancellation),
                await context.PropertyValues.CountAsync(value => value.PropertyId == seededCase.PropertyId, Cancellation),
                await context.Loans.CountAsync(
                    loan => loan.Id == seededCase.MortgageLoanId || loan.Id == seededCase.BankLoanId,
                    Cancellation),
                await context.Goals.CountAsync(goal => goal.PersonId == seededCase.PersonId, Cancellation),
                await context.CalculatorRuns.CountAsync(run => run.PersonId == seededCase.PersonId, Cancellation),
                await context.Households.CountAsync(household => household.Id == seededCase.HouseholdId, Cancellation),
                await context.People.CountAsync(person => seededCase.PlaceholderIds.Contains(person.Id), Cancellation),
                await context.Economies.CountAsync(
                    income => income.PersonId == seededCase.PersonId || seededCase.PlaceholderIds.Contains(income.PersonId),
                    Cancellation));
        });

    private sealed record SeededCase(
        Guid PersonId,
        Guid PropertyId,
        Guid MortgageLoanId,
        Guid BankLoanId,
        Guid HouseholdId,
        IReadOnlyList<Guid> PlaceholderIds);

    /// <summary>How many of a case's rows are left, each table counted by the ids the case was seeded with.</summary>
    private sealed record CaseRows(
        int People,
        int Properties,
        int Valuations,
        int Loans,
        int Goals,
        int Runs,
        int Households,
        int Placeholders,
        int Incomes);
}
