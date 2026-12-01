using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.IntegrationTests.Persistence.Rpc;

/// <summary>Calls one Postgres function through the wrapper the API calls it through.</summary>
internal delegate Task CallRpc(
    IServiceProvider services,
    PlatformPerson person,
    CancellationToken cancellationToken);

/// <summary>Counts what a successful call left behind, read outside the scope that made it.</summary>
internal delegate Task<int> CountRowsTheRpcWrote(
    PlatformDbContext db,
    PlatformPerson person,
    CancellationToken cancellationToken);

/// <summary>
/// The six functions a wrapper in <c>Infrastructure/Persistence/Rpc/</c> binds, and the role
/// whose EXECUTE grant admits each. The rest are called only by another function or a trigger;
/// see <c>docs/api/reference/postgres-functions.md</c>.
/// </summary>
internal static class RpcGrantMatrix
{
    /// <summary>The one reachable function granted to <c>authenticated</c>.</summary>
    internal const string AppendConsentEventName = "append_consent_event";

    /// <summary>A property the onboarding functions accept, so a refusal is never validation.</summary>
    private const string PropertyJson =
        """
        {"address":"Bevillingsvej 3","zip_code":8000,"city":"Aarhus","property_type":"villa","square_meters":121}
        """;

    /// <summary>One goal, the smallest shape <c>save_onboarding_goals</c> writes a row for.</summary>
    private const string GoalsJson = """[{"kind":"renovation"}]""";

    /// <summary>One consent, the smallest shape <c>save_contact_with_consents</c> writes.</summary>
    private const string ConsentsJson = """[{"consent_type":"marketing_information","granted":true}]""";

    /// <summary>
    /// The five functions granted to <c>service_role</c> alone. Each entry counts the row its call
    /// creates, because a wrapper that bound the wrong argument still returns without throwing.
    /// </summary>
    internal static IReadOnlyDictionary<string, ReachableRpc> BackendOnly { get; } =
        new Dictionary<string, ReachableRpc>(StringComparer.Ordinal)
        {
            ["start_onboarding_session"] = new(
                (services, person, token) => services.GetRequiredService<OnboardingRpc>().StartOnboardingSession(
                    person.PersonId,
                    PropertyJson,
                    estimatedValue: 3_100_000m,
                    valueSource: "avm",
                    token),
                (db, person, token) => db.Properties.CountAsync(
                    row => row.People.Any(owner => owner.Id == person.PersonId),
                    token)),
            ["save_onboarding_goals"] = new(
                (services, person, token) => services.GetRequiredService<OnboardingRpc>()
                    .SaveOnboardingGoals(person.PersonId, GoalsJson, token),
                (db, person, token) => db.Goals.CountAsync(row => row.PersonId == person.PersonId, token)),
            ["save_onboarding_loans"] = new(
                (services, person, token) => services.GetRequiredService<OnboardingRpc>()
                    .SaveOnboardingLoans(person.PersonId, LoansJson(), propertyId: null, token),
                (db, person, token) => db.Loans.CountAsync(
                    row => row.People.Any(owner => owner.Id == person.PersonId),
                    token)),
            ["save_contact_with_consents"] = new(
                (services, person, token) => services.GetRequiredService<OnboardingRpc>()
                    .SaveContactWithConsents(person.PersonId, Contact(), token),
                (db, person, token) => db.ConsentEvents.CountAsync(row => row.PersonId == person.PersonId, token)),
            ["create_calculator_run"] = new(
                (services, person, token) => services.GetRequiredService<CalculatorRpc>().CreateCalculatorRun(
                    person.PersonId,
                    "refinancing",
                    CalculatorRunFixtures.Run,
                    token),
                (db, person, token) => db.CalculatorRuns.CountAsync(row => row.PersonId == person.PersonId, token)),
        };

    /// <summary>Kept out of <see cref="BackendOnly"/> because it is granted to <c>authenticated</c>.</summary>
    internal static ReachableRpc AppendConsentEvent { get; } = new(
        (services, _, token) => services.GetRequiredService<ConsentRpc>()
            .AppendConsentEvent("marketing_information", granted: true, "preference_center", token),
        (db, person, token) => db.ConsentEvents.CountAsync(row => row.PersonId == person.PersonId, token));

    /// <summary>All six, the set the wrappers must match.</summary>
    internal static IReadOnlyList<string> ReachableFunctionNames { get; } =
        [.. BackendOnly.Keys, AppendConsentEventName];

    /// <summary>
    /// A <c>realkredit</c> loan, so the call also writes its <c>mortgage_loan</c> detail; a
    /// wrapper that reached only the first of the three tables would still count one loan.
    /// </summary>
    private static string LoansJson() =>
        $$"""
        [{"id":"{{Guid.NewGuid()}}","category":"realkredit","remaining_debt":1250000,"interest_rate":3.5,
          "remaining_term_years":20,"rate_type":"variabel","variable_subtype":"f5"}]
        """;

    /// <summary>A contact with one consent, unique per call because the email is unique.</summary>
    private static ContactConsentWrite Contact() => new(
        FirstName: "Ada",
        LastName: "Lovelace",
        Email: $"{Guid.NewGuid():N}@example.com",
        ConsentsJson: ConsentsJson,
        Source: "signup_form");

    /// <param name="Call">Invokes the function through its wrapper.</param>
    /// <param name="RowsWritten">Counts the row a successful call creates.</param>
    internal sealed record ReachableRpc(CallRpc Call, CountRowsTheRpcWrote RowsWritten);
}
