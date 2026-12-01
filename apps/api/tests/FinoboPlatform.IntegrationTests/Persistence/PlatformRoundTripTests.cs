using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// One row of every <c>platform</c> relation written and read back through EF Core. <c>person</c> and
/// <c>consent_event</c> go through the provisioner and <c>append_consent_event</c>, as in the product.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PlatformRoundTripTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>
    /// What a test assigns to <c>updated_at</c> to see whether EF sends it. Far
    /// enough in the past that no trigger stamp can collide with it.
    /// </summary>
    private static readonly DateTime AssignedUpdatedAt = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Person_is_created_by_the_auth_trigger_and_updates_through_ef()
    {
        var person = await database.NewPersonAsync(Cancellation);

        await database.ModifyAsServiceRole(async context =>
        {
            var row = await context.People.SingleAsync(candidate => candidate.Id == person.PersonId, Cancellation);
            row.FirstName = "Ada";
            row.ZipCode = 2100;
        }, Cancellation);

        var stored = await ReadPerson(person.PersonId);

        Assert.Equal("Ada", stored.FirstName);
        Assert.Equal(2100, stored.ZipCode);

        // Postgres stamped this, not EF: the model marks updated_at as
        // store-generated because a set_updated_at trigger owns the column.
        Assert.True(stored.UpdatedAt > stored.CreatedAt);
    }

    [Fact]
    public async Task Person_update_as_authenticated_discards_an_assigned_updated_at()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var readBack = await database.QueryAsAuthenticated(
            person.AuthUserId,
            services => RenameAndStampUpdatedAt(services.Context(), person.PersonId),
            Cancellation);

        var stored = await ReadPerson(person.PersonId);

        Assert.Equal("Grace", stored.FirstName);
        Assert.NotEqual(AssignedUpdatedAt, stored.UpdatedAt);
        Assert.Equal(stored.UpdatedAt, readBack);
    }

    [Fact]
    public async Task Consent_event_and_the_consent_view_round_trip_as_authenticated()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var appended = await AppendMarketingConsent(person);

        // A second subject of this test's own makes the count below evidence of RLS: the
        // consent view is security_invoker, so consent_event's select-own policy has to hide this row.
        var other = await database.NewPersonAsync(Cancellation);
        await AppendMarketingConsent(other);

        var current = await database.QueryAsAuthenticated(
            person.AuthUserId,
            CurrentConsents,
            Cancellation);

        Assert.Equal(person.PersonId, appended.PersonId);
        Assert.Equal("v25-06-2026", appended.PolicyVersion);

        var visible = Assert.Single(current);
        Assert.Equal(person.PersonId, visible.PersonId);
        Assert.True(visible.Granted);
    }

    [Fact]
    public async Task Property_round_trips_with_its_person_link_and_valuation()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var property = new Property
        {
            Address = "Rådhuspladsen 1",
            ZipCode = 1550,
            City = "København",
            PropertyType = "villa",
            SquareMeters = 132,
        };

        await database.AddAsServiceRole(context =>
        {
            property.People.Add(ExistingPerson(context, person.PersonId));
            context.Properties.Add(property);
            context.PropertyValues.Add(new PropertyValue
            {
                Property = property,
                Value = 4_250_000m,
                Source = "avm",
            });
        }, Cancellation);

        var stored = await database.QueryAsServiceRole(
            services => services.Context().Properties
                .AsNoTracking()
                .Include(row => row.People)
                .Include(row => row.PropertyValues)
                .SingleAsync(row => row.Id == property.Id, Cancellation));

        Assert.Equal(person.PersonId, Assert.Single(stored.People).Id);
        Assert.Equal(4_250_000m, Assert.Single(stored.PropertyValues).Value);
    }

    [Fact]
    public async Task Property_update_leaves_updated_at_to_the_trigger()
    {
        var property = new Property
        {
            Address = $"Stampevej {Guid.NewGuid():N}",
            ZipCode = 8000,
            City = "Aarhus",
            PropertyType = "villa",
            SquareMeters = 110,
        };

        await database.AddAsServiceRole(context => context.Properties.Add(property), Cancellation);

        var readBack = await database.QueryAsServiceRole(async services =>
        {
            var context = services.Context();
            var row = await context.Properties.SingleAsync(candidate => candidate.Id == property.Id, Cancellation);
            row.SquareMeters = 118;
            row.UpdatedAt = AssignedUpdatedAt;

            await context.SaveChangesAsync(Cancellation);

            return row.UpdatedAt;
        });

        var stored = await database.QueryAsServiceRole(services => services.Context().Properties
            .AsNoTracking()
            .SingleAsync(row => row.Id == property.Id, Cancellation));

        Assert.Equal(118, stored.SquareMeters);
        Assert.NotEqual(AssignedUpdatedAt, readBack);
        Assert.Equal(stored.UpdatedAt, readBack);
    }

    [Fact]
    public async Task Loan_round_trips_with_its_person_link_and_mortgage_detail()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var loan = NewMortgageLoan(1_800_000m);
        loan.RateType = "variabel";

        await database.AddAsServiceRole(context =>
        {
            loan.People.Add(ExistingPerson(context, person.PersonId));
            context.Loans.Add(loan);
            context.MortgageLoans.Add(new MortgageLoan
            {
                Loan = loan,
                VariableSubtype = "f5",
                RefinancingDate = new DateOnly(2029, 4, 1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            });
        }, Cancellation);

        var stored = await database.QueryAsServiceRole(
            services => services.Context().Loans
                .AsNoTracking()
                .Include(row => row.People)
                .Include(row => row.MortgageLoan)
                .SingleAsync(row => row.Id == loan.Id, Cancellation));

        Assert.Equal(person.PersonId, Assert.Single(stored.People).Id);
        Assert.Equal("f5", stored.MortgageLoan?.VariableSubtype);
        Assert.Equal(1_800_000m, stored.RemainingDebt);
    }

    [Fact]
    public async Task Loan_update_leaves_updated_at_to_the_trigger()
    {
        var loan = NewMortgageLoan(1_200_000m);

        await database.AddAsServiceRole(context => context.Loans.Add(loan), Cancellation);

        var readBack = await database.QueryAsServiceRole(async services =>
        {
            var context = services.Context();
            var row = await context.Loans.SingleAsync(candidate => candidate.Id == loan.Id, Cancellation);
            row.InterestRate = 3.75m;
            row.UpdatedAt = AssignedUpdatedAt;

            await context.SaveChangesAsync(Cancellation);

            return row.UpdatedAt;
        });

        var stored = await database.QueryAsServiceRole(services => services.Context().Loans
            .AsNoTracking()
            .SingleAsync(row => row.Id == loan.Id, Cancellation));

        Assert.Equal(3.75m, stored.InterestRate);
        Assert.NotEqual(AssignedUpdatedAt, readBack);
        Assert.Equal(stored.UpdatedAt, readBack);
    }

    // 9,999,999,999 kr of debt over a 0.01 kr value: the loan-to-value column has no fixed precision to overflow.
    [Fact]
    public async Task Calculator_run_round_trips_with_its_audit_and_its_figures()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var run = new CalculatorRun
        {
            PersonId = person.PersonId,
            CalculatorKey = CalculatorKeys.Refinancing,
            CalculatorAudit = new CalculatorAudit
            {
                Input = """{"property":{"value":3000000}}""",
                Output = """{"current":{"monthlyPayment":7200}}""",
            },
            CalculatorResultRefinancing = new CalculatorResultRefinancing
            {
                RulesVersion = "1",
                CurrentMonthlyPayment = 7_200m,
                NewMonthlyPayment = 3_000m,
                MonthlySavings = 4_200m,
                YearlySavings = 51_000m,
                DebtReduction = 0m,
                FreeEquity = 2_490_000m,
                LoanToValue = 999_999_999_900m,
            },
        };

        await database.AddAsServiceRole(context => context.CalculatorRuns.Add(run), Cancellation);

        var stored = await database.QueryAsServiceRole(
            services => services.Context().CalculatorRuns
                .AsNoTracking()
                .Include(row => row.CalculatorAudit)
                .Include(row => row.CalculatorResultRefinancing)
                .SingleAsync(row => row.Id == run.Id, Cancellation));

        Assert.Contains("3000000", stored.CalculatorAudit!.Input, StringComparison.Ordinal);
        Assert.Equal(
            (51_000m, 999_999_999_900m),
            (stored.CalculatorResultRefinancing!.YearlySavings, stored.CalculatorResultRefinancing.LoanToValue));
    }

    [Fact]
    public async Task Goal_round_trips()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var goal = new Goal
        {
            PersonId = person.PersonId,
            Kind = "other",
            FreeText = "Ny carport",
        };

        await database.AddAsServiceRole(context => context.Goals.Add(goal), Cancellation);

        var stored = await database.QueryAsServiceRole(
            services => services.Context().Goals.AsNoTracking().SingleAsync(row => row.Id == goal.Id, Cancellation));

        Assert.Equal(("other", "Ny carport"), (stored.Kind, stored.FreeText));
    }

    [Fact]
    public async Task Service_token_round_trips()
    {
        var token = new ServiceToken
        {
            Name = $"round-trip-{Guid.NewGuid():N}",
            Purpose = "hubspot_sync",
            TokenHash = new string('b', 64),
        };

        await database.AddAsServiceRole(context => context.ServiceTokens.Add(token), Cancellation);

        var stored = await database.QueryAsServiceRole(
            services => services.Context().ServiceTokens.AsNoTracking().SingleAsync(row => row.Id == token.Id, Cancellation));

        Assert.Equal("hubspot_sync", stored.Purpose);
        Assert.Null(stored.RevokedAt);
    }

    [Fact]
    public async Task Property_enrichment_cache_round_trips()
    {
        var cached = new PropertyEnrichmentCache
        {
            Address = $"Testvej {Guid.NewGuid():N}",
            BbrNumber = "1234-5678",
            PropertyData = """{"source":"raadtilbolig","squareMeters":132}""",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
        };

        await database.AddAsServiceRole(
            context => context.PropertyEnrichmentCaches.Add(cached),
            Cancellation);

        var stored = await database.QueryAsServiceRole(
            services => services.Context().PropertyEnrichmentCaches
                .AsNoTracking()
                .SingleAsync(row => row.Id == cached.Id, Cancellation));

        Assert.Equal("1234-5678", stored.BbrNumber);
    }

    [Fact]
    public async Task Consent_policy_version_round_trips()
    {
        // In the future: get_current_consent_policy_version() serves the newest row already in effect,
        // so a past date would change what every other consent test asserts.
        var version = new ConsentPolicyVersion
        {
            PolicyVersion = "v01-01-2099",
            EffectiveFrom = new DateTime(2099, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            CreatedBy = "round-trip test",
        };

        await database.AddAsServiceRole(
            context => context.ConsentPolicyVersions.Add(version),
            Cancellation);

        var stored = await database.QueryAsServiceRole(
            services => services.Context().ConsentPolicyVersions
                .AsNoTracking()
                .SingleAsync(row => row.Id == version.Id, Cancellation));

        Assert.Equal("v01-01-2099", stored.PolicyVersion);
    }

    private static Loan NewMortgageLoan(decimal remainingDebt) => new()
    {
        Category = "realkredit",
        RateType = "fast",
        InterestRate = 4.25m,
        RemainingTermYears = 25,
        RemainingDebt = remainingDebt,
    };

    /// <summary>
    /// A stub for a person the trigger already created, attached as unchanged so
    /// EF adds only the join row and never tries to insert the person.
    /// </summary>
    private static Person ExistingPerson(PlatformDbContext context, Guid personId)
    {
        var person = new Person { Id = personId };
        context.Attach(person);

        return person;
    }

    /// <summary>
    /// Renames the person, which the grant allows, and assigns <c>updated_at</c> in the same unit of
    /// work, so the only variable is whether EF sends the timestamp.
    /// </summary>
    /// <returns>What the entity holds afterwards: Postgres's value if the model fetched it back.</returns>
    private static async Task<DateTime> RenameAndStampUpdatedAt(PlatformDbContext context, Guid personId)
    {
        var row = await context.People.SingleAsync(candidate => candidate.Id == personId, Cancellation);
        row.FirstName = "Grace";
        row.UpdatedAt = AssignedUpdatedAt;

        await context.SaveChangesAsync(Cancellation);

        return row.UpdatedAt;
    }

    private static async Task<IReadOnlyList<Consent>> CurrentConsents(IServiceProvider services) =>
        await services.GetRequiredService<PlatformDbContext>()
            .Consents
            .AsNoTracking()
            .ToListAsync(Cancellation);

    private Task<ConsentEvent> AppendMarketingConsent(PlatformPerson person) =>
        database.QueryAsAuthenticated(
            person.AuthUserId,
            services => services.GetRequiredService<ConsentRpc>()
                .AppendConsentEvent("marketing_information", granted: true, "preference_center", Cancellation),
            Cancellation);

    private Task<Person> ReadPerson(Guid personId) => database.QueryAsServiceRole(
        services => services.Context().People
            .AsNoTracking()
            .SingleAsync(row => row.Id == personId, Cancellation));
}
