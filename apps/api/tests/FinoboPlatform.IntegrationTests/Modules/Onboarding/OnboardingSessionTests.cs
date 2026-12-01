using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Onboarding;

/// <summary>
/// <c>platform.start_onboarding_session</c>: the property, its link to the person and the first
/// valuation are one write, so the positive case asserts all three tables. <c>p_value_source</c> has
/// no default, because a valuation of unknown origin would reach a customer unattributed.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class OnboardingSessionTests(PlatformDatabaseFixture database)
{
    private const decimal EstimatedValue = 3_100_000m;

    private const string ValuationSource = PropertyValueSignals.Avm;

    /// <summary>
    /// Outside <c>property_value_source_check</c>, so the valuation insert fails
    /// after the property and its link have already been written.
    /// </summary>
    private const string UnacceptedValuationSource = "guesswork";

    private const string PropertyJson =
        """
        {"address":"Sessionsvej 11","zip_code":8000,"city":"Aarhus","property_type":"villa","square_meters":118}
        """;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task One_call_writes_the_property_its_person_link_and_its_valuation()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var propertyId = await StartSession(person, EstimatedValue, ValuationSource);
        var session = await SessionOf(propertyId, person.PersonId);

        Assert.Equal(
            new SessionRow("Sessionsvej 11", OwnersAmongThem: 1, Valuations: 1, EstimatedValue, ValuationSource),
            session);
    }

    [Fact]
    public async Task A_valuation_without_a_source_is_refused_and_leaves_no_property_behind()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            StartSession(person, EstimatedValue, valueSource: null));

        var afterRefusal = await PropertiesOf(person);

        await StartSession(person, EstimatedValue, ValuationSource);
        var afterSource = await PropertiesOf(person);

        Assert.Equal("22004", refusal.SqlState);
        Assert.Equal("p_value_source must be provided when p_estimated_value is set", refusal.MessageText);
        Assert.Equal(0, afterRefusal);
        Assert.Equal(1, afterSource);
    }

    // The four the platform writes, read off the code rather than restated, so the check and the
    // spelling cannot drift apart unnoticed.
    public static TheoryData<string> WrittenSources => [.. ValueSources.All.Select(source => source.WireValue())];

    [Theory]
    [MemberData(nameof(WrittenSources))]
    public async Task Every_value_source_the_platform_writes_is_accepted(string valueSource)
    {
        var person = await database.NewPersonAsync(Cancellation);

        var propertyId = await StartSession(person, EstimatedValue, valueSource);

        Assert.Equal(valueSource, (await SessionOf(propertyId, person.PersonId))?.Source);
    }

    [Theory]
    [InlineData(UnacceptedValuationSource)]
    [InlineData("raadtilbolig")]
    [InlineData("bbr")]
    [InlineData("resights")]
    [InlineData("bank_appraisal")]
    public async Task A_valuation_source_the_schema_rejects_leaves_no_property_behind(string valueSource)
    {
        var person = await database.NewPersonAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            StartSession(person, EstimatedValue, valueSource));

        var properties = await PropertiesOf(person);

        Assert.Equal("23514", refusal.SqlState);
        Assert.Equal("property_value_source_check", refusal.ConstraintName);
        Assert.Equal(0, properties);
    }

    private Task<Guid> StartSession(PlatformPerson person, decimal? estimatedValue, string? valueSource) =>
        database.QueryAsServiceRole(services => services.GetRequiredService<OnboardingRpc>()
            .StartOnboardingSession(person.PersonId, PropertyJson, estimatedValue, valueSource, Cancellation));

    private Task<int> PropertiesOf(PlatformPerson person) =>
        database.QueryAsServiceRole(services => services.Context().Properties
            .CountAsync(row => row.People.Any(owner => owner.Id == person.PersonId), Cancellation));

    private Task<SessionRow?> SessionOf(Guid propertyId, Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().Properties
            .AsNoTracking()
            .Where(row => row.Id == propertyId)
            .Select(row => new SessionRow(
                row.Address,
                row.People.Count(owner => owner.Id == personId),
                row.PropertyValues.Count,
                row.PropertyValues.Select(valuation => (decimal?)valuation.Value).FirstOrDefault(),
                row.PropertyValues.Select(valuation => valuation.Source).FirstOrDefault()))
            .SingleOrDefaultAsync(Cancellation));

    /// <summary>
    /// The three tables one call touches, read as one row so a case states the
    /// whole outcome instead of three separately satisfiable counts.
    /// </summary>
    private sealed record SessionRow(
        string? Address,
        int OwnersAmongThem,
        int Valuations,
        decimal? Value,
        string? Source);
}
