using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using HouseholdFieldRules = FinoboPlatform.Core.Modules.Household.HouseholdFieldRules;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>
/// Seeds subjects that own one row in every table a per-person policy filters, so an
/// isolation test states the expectation instead of building a fixture. Every row goes
/// through the seam the product writes it through, and nothing connects as an owner or a
/// superuser — so the harness cannot seed a row the application would be refused, and a
/// revoked grant fails the seeding rather than passing the test that depends on it.
/// <c>service_token</c> and <c>consent_policy_version</c> are left
/// unseeded: none carries a policy, so they belong to the deny cases instead.
/// </summary>
internal static class PlatformSeeding
{
    private const string PropertyJson =
        """
        {"address":"Isolationsvej 7","zip_code":8000,"city":"Aarhus","property_type":"villa","square_meters":118}
        """;

    private const string GoalsJson =
        """[{"kind":"renovation"}]""";

    /// <summary>
    /// A person row with an account attached, and one row in every policy-carrying
    /// table.
    /// </summary>
    /// <returns>The seeded subject, with the id of each row it owns.</returns>
    internal static async Task<PlatformSubject> NewSubjectAsync(
        this PlatformDatabaseFixture database,
        CancellationToken cancellationToken)
    {
        var person = await database.NewPersonAsync(cancellationToken);

        // First, and in a scope of its own, because it is the one row that has
        // to be written as the subject itself: append_consent_event takes no
        // person argument and derives it from auth.uid().
        var consentEventId = await database.QueryAsAuthenticated(
            person.AuthUserId,
            services => AppendConsentAsync(services, cancellationToken),
            cancellationToken);

        return await database
            .QueryAsServiceRole(services => SeedBackendRowsAsync(services, person, consentEventId, cancellationToken));
    }

    /// <summary>
    /// <paramref name="count"/> distinct subjects, seeded one after another so a failure names
    /// the subject that failed instead of arriving as one of N simultaneous faults.
    /// </summary>
    internal static async Task<IReadOnlyList<PlatformSubject>> NewSubjectsAsync(
        this PlatformDatabaseFixture database,
        int count,
        CancellationToken cancellationToken)
    {
        var subjects = new List<PlatformSubject>(count);

        for (var seeded = 0; seeded < count; seeded++)
        {
            subjects.Add(await database.NewSubjectAsync(cancellationToken));
        }

        return subjects;
    }

    private static async Task<Guid> AppendConsentAsync(
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var appended = await services.GetRequiredService<ConsentRpc>()
            .AppendConsentEvent("marketing_information", granted: true, "preference_center", cancellationToken);

        return appended.Id;
    }

    private static async Task<PlatformSubject> SeedBackendRowsAsync(
        IServiceProvider services,
        PlatformPerson person,
        Guid consentEventId,
        CancellationToken cancellationToken)
    {
        // Supplied rather than returned: save_onboarding_loans requires every
        // row it is given to carry its own id.
        var mortgageLoanId = Guid.NewGuid();
        var bankLoanId = Guid.NewGuid();

        var propertyId = await SeedOnboardingAsync(
            services, person.PersonId, mortgageLoanId, bankLoanId, cancellationToken);
        var auditId = await SeedCalculatorRunAsync(services, person.PersonId, cancellationToken);
        var (householdId, householdMemberPersonId) = await SeedHouseholdAsync(
            services, person.PersonId, cancellationToken);
        var inviteId = await SeedHouseholdInviteAsync(
            services, householdId, person.PersonId, householdMemberPersonId, cancellationToken);

        return new PlatformSubject
        {
            Person = person,
            ConsentEventId = consentEventId,
            PropertyId = propertyId,
            PropertyValueId = await ValuationOfAsync(services, propertyId, cancellationToken),
            MortgageLoanId = mortgageLoanId,
            BankLoanId = bankLoanId,
            GoalId = await GoalOfAsync(services, person.PersonId, cancellationToken),
            CalculatorAuditId = auditId,
            HouseholdId = householdId,
            HouseholdMemberPersonId = householdMemberPersonId,
            InviteId = inviteId,
        };
    }

    /// <summary>
    /// The property with its person link and valuation, both loans with their links and the
    /// mortgage detail, and the goal.
    /// </summary>
    /// <returns>The property id, the only one of them the functions generate.</returns>
    internal static async Task<Guid> SeedOnboardingAsync(
        IServiceProvider services,
        Guid personId,
        Guid mortgageLoanId,
        Guid bankLoanId,
        CancellationToken cancellationToken)
    {
        var onboarding = services.GetRequiredService<OnboardingRpc>();

        var propertyId = await onboarding.StartOnboardingSession(
            personId,
            PropertyJson,
            estimatedValue: 3_100_000m,
            valueSource: "avm",
            cancellationToken);

        await onboarding.SaveOnboardingLoans(
            personId,
            LoansJson(mortgageLoanId, bankLoanId),
            propertyId,
            cancellationToken);
        await onboarding.SaveOnboardingGoals(personId, GoalsJson, cancellationToken);

        return propertyId;
    }

    /// <summary>One calculator run with its figures, so the subject owns exactly one <c>calculator_result_refinancing</c> row.</summary>
    internal static Task<Guid> SeedCalculatorRunAsync(
        IServiceProvider services,
        Guid personId,
        CancellationToken cancellationToken) =>
        services.GetRequiredService<CalculatorRpc>().CreateCalculatorRun(
            personId,
            CalculatorKeys.Onboarding,
            CalculatorRunFixtures.Run,
            cancellationToken);

    /// <summary>
    /// One household, the caller linked to it, and a second person in the same household so
    /// <c>person: select household</c> has a row <c>person: select own</c> cannot explain.
    /// </summary>
    private static async Task<(Guid HouseholdId, Guid MemberPersonId)> SeedHouseholdAsync(
        IServiceProvider services,
        Guid personId,
        CancellationToken cancellationToken)
    {
        var context = services.Context();
        var householdId = Guid.NewGuid();
        var memberPersonId = Guid.NewGuid();

        context.Households.Add(new Household { Id = householdId });

        var caller = await context.People
            .SingleAsync(row => row.Id == personId, cancellationToken);
        caller.HouseholdId = householdId;

        context.People.Add(new Person { Id = memberPersonId, HouseholdId = householdId });
        context.Economies.Add(new Economy { PersonId = memberPersonId });
        await context.SaveChangesAsync(cancellationToken);

        return (householdId, memberPersonId);
    }

    /// <summary>
    /// A live invite on the household, from the caller to <paramref name="memberPersonId"/> —
    /// subject of <c>household_invite: select household</c>. Hashed the same way send will:
    /// <see cref="ServiceTokenSecret.Hash"/> of a minted secret, never a made-up hex string.
    /// </summary>
    private static async Task<Guid> SeedHouseholdInviteAsync(
        IServiceProvider services,
        Guid householdId,
        Guid personId,
        Guid memberPersonId,
        CancellationToken cancellationToken)
    {
        var context = services.Context();
        var invite = new HouseholdInvite
        {
            HouseholdId = householdId,
            InvitedByPersonId = personId,
            InvitedPersonId = memberPersonId,
            TokenHash = ServiceTokenSecret.Hash(ServiceTokenSecret.Generate()),
            ExpiresAt = DateTime.UtcNow.Add(HouseholdFieldRules.InviteTtl),
            MailedAt = DateTime.UtcNow,
        };

        context.HouseholdInvites.Add(invite);
        await context.SaveChangesAsync(cancellationToken);

        return invite.Id;
    }

    /// <summary>
    /// The subject's valuation row. <c>SingleAsync</c> here and below: a subject owns exactly
    /// one row per table, so a second one means the seeding changed and every count assertion
    /// built on it is already wrong.
    /// </summary>
    private static Task<Guid> ValuationOfAsync(
        IServiceProvider services,
        Guid propertyId,
        CancellationToken cancellationToken) =>
        services.Context().PropertyValues
            .Where(row => row.PropertyId == propertyId)
            .Select(row => row.Id)
            .SingleAsync(cancellationToken);

    /// <summary>The subject's goal row.</summary>
    private static Task<Guid> GoalOfAsync(
        IServiceProvider services,
        Guid personId,
        CancellationToken cancellationToken) =>
        services.Context().Goals
            .Where(row => row.PersonId == personId)
            .Select(row => row.Id)
            .SingleAsync(cancellationToken);

    /// <summary>
    /// Two loans, because mortgage detail is written for <c>realkredit</c> only: the first
    /// carries the subject's <c>mortgage_loan</c> row and the second deliberately has none,
    /// which is the only free target a subject can offer <c>mortgage_loan: insert own</c>.
    /// </summary>
    private static string LoansJson(Guid mortgageLoanId, Guid bankLoanId) =>
        $$"""
        [{"id":"{{mortgageLoanId}}","category":"realkredit","remaining_debt":1250000,"interest_rate":3.5,
          "remaining_term_years":20,"rate_type":"variabel","variable_subtype":"f5"},
         {"id":"{{bankLoanId}}","category":"banklaan","remaining_debt":300000,"interest_rate":6.0,
          "remaining_term_years":8,"rate_type":"fast"}]
        """;
}
