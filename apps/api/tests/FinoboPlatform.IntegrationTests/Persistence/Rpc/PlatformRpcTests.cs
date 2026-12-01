using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence.Rpc;

/// <summary>
/// The five <c>service_role</c> wrappers against the real functions, asserting each call's effect: a
/// misspelled argument or a jsonb sent as text fails only at run time. <see cref="PlatformRoundTripTests"/>
/// covers <c>append_consent_event</c>.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PlatformRpcTests(PlatformDatabaseFixture database)
{
    private const string PropertyJson =
        """
        {"address":"Nørrebrogade 5","zip_code":2200,"city":"København","property_type":"ejerlejlighed","square_meters":78}
        """;

    private const string RenovationGoalJson = """[{"kind":"renovation"}]""";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task start_onboarding_session_creates_the_property_its_link_and_its_valuation()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var propertyId = await database.QueryAsServiceRole(
            services => services.GetRequiredService<OnboardingRpc>().StartOnboardingSession(
                person.PersonId,
                PropertyJson,
                estimatedValue: 3_100_000m,
                valueSource: "avm",
                Cancellation));

        var stored = await database.QueryAsServiceRole(
            services => services.Context().Properties
                .AsNoTracking()
                .Include(row => row.People)
                .Include(row => row.PropertyValues)
                .SingleAsync(row => row.Id == propertyId, Cancellation));

        Assert.Equal("Nørrebrogade 5", stored.Address);
        Assert.Equal(person.PersonId, Assert.Single(stored.People).Id);
        Assert.Equal(3_100_000m, Assert.Single(stored.PropertyValues).Value);
    }

    [Fact]
    public async Task start_onboarding_session_rejects_a_valuation_without_its_provenance()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var rejection = await Assert.ThrowsAsync<PostgresException>(() =>
            database.QueryAsServiceRole(
                services => services.GetRequiredService<OnboardingRpc>().StartOnboardingSession(
                    person.PersonId,
                    PropertyJson,
                    estimatedValue: 3_100_000m,
                    valueSource: null,
                    Cancellation)));

        Assert.Equal("22004", rejection.SqlState);
    }

    [Fact]
    public async Task save_onboarding_goals_replaces_the_previous_set()
    {
        var person = await database.NewPersonAsync(Cancellation);

        await SaveGoals(person.PersonId, RenovationGoalJson);
        await SaveGoals(person.PersonId, """[{"kind":"move"}]""");

        var kinds = await database.QueryAsServiceRole(
            services => services.Context().Goals
                .AsNoTracking()
                .Where(row => row.PersonId == person.PersonId)
                .Select(row => row.Kind)
                .ToListAsync(Cancellation));

        Assert.Equal("move", Assert.Single(kinds));
    }

    [Fact]
    public async Task save_onboarding_goals_is_refused_to_authenticated()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            database.RunAsAuthenticated(
                person.AuthUserId,
                services => services.GetRequiredService<OnboardingRpc>()
                    .SaveOnboardingGoals(person.PersonId, RenovationGoalJson, Cancellation),
                Cancellation));

        Assert.Equal("42501", refusal.SqlState);
    }

    [Fact]
    public async Task save_onboarding_loans_writes_the_loan_its_link_and_its_mortgage_detail()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var loanId = Guid.NewGuid();

        await database.RunAsServiceRole(
            services => services.GetRequiredService<OnboardingRpc>().SaveOnboardingLoans(
                person.PersonId,
                MortgageLoanJson(loanId),
                propertyId: null,
                Cancellation));

        var stored = await database.QueryAsServiceRole(
            services => services.Context().Loans
                .AsNoTracking()
                .Include(row => row.People)
                .Include(row => row.MortgageLoan)
                .SingleAsync(row => row.Id == loanId, Cancellation));

        Assert.Equal(person.PersonId, Assert.Single(stored.People).Id);
        Assert.Equal("f3", stored.MortgageLoan?.VariableSubtype);
    }

    [Fact]
    public async Task save_contact_with_consents_writes_the_pii_and_its_consent_events()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var contact = new ContactConsentWrite(
            FirstName: "Ada",
            LastName: "Lovelace",
            Email: "ada@example.com",
            ConsentsJson: """[{"consent_type":"marketing_information","granted":true}]""",
            Source: "signup_form",
            Phone: "+4520000001");

        await database.RunAsServiceRole(
            services => services.GetRequiredService<OnboardingRpc>()
                .SaveContactWithConsents(person.PersonId, contact, Cancellation));

        var stored = await database.QueryAsServiceRole(
            services => services.Context().People
                .AsNoTracking()
                .Include(row => row.ConsentEvents)
                .SingleAsync(row => row.Id == person.PersonId, Cancellation));

        Assert.Equal("Lovelace", stored.LastName);
        Assert.True(Assert.Single(stored.ConsentEvents).Granted);
    }

    [Fact]
    public async Task create_calculator_run_writes_the_run_its_audit_and_its_figures()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var runId = await database.QueryAsServiceRole(
            services => services.GetRequiredService<CalculatorRpc>().CreateCalculatorRun(
                person.PersonId,
                "refinancing",
                CalculatorRunFixtures.Run,
                Cancellation));

        var stored = await database.QueryAsServiceRole(
            services => services.Context().CalculatorRuns
                .AsNoTracking()
                .Include(row => row.CalculatorAudit)
                .Include(row => row.CalculatorResultRefinancing)
                .SingleAsync(row => row.Id == runId, Cancellation));

        Assert.Contains("3100000", stored.CalculatorAudit!.Input, StringComparison.Ordinal);
        Assert.Equal(
            ("1", 2000m, 0.371m),
            (stored.CalculatorResultRefinancing!.RulesVersion,
             stored.CalculatorResultRefinancing.MonthlySavings,
             stored.CalculatorResultRefinancing.LoanToValue));
    }

    private static string MortgageLoanJson(Guid loanId) =>
        $$"""
        [{"id":"{{loanId}}","category":"realkredit","remaining_debt":1750000,"interest_rate":4.25,
          "remaining_term_years":25,"rate_type":"variabel","variable_subtype":"f3"}]
        """;

    private Task SaveGoals(Guid personId, string goalsJson) => database.RunAsServiceRole(
        services => services.GetRequiredService<OnboardingRpc>()
            .SaveOnboardingGoals(personId, goalsJson, Cancellation));
}
