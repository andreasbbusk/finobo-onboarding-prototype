using System.Globalization;
using System.Net;
using System.Text.Json;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.IntegrationTests.Harness;
using FinoboPlatform.UnitTests.Support.Examples;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Onboarding;

/// <summary>Register with loans, then read the result, against real Postgres: only a real database shows the recall serves that run.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class OnboardingResultRecallTests(PlatformDatabaseFixture database)
{
    private const string CreateAccountPath = "/onboarding/create-account";

    private const string ConfirmAccountPath = "/onboarding/confirm-account";

    private const string ResultPath = "/onboarding/result";

    // Compared sorted: the recall's order is OnboardingRecallRepositoryTests' subject.
    private static readonly string[] SubmittedGoalKinds = ["other", "renovation"];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // The spec's example 1, sent with fresh loan ids so the audit can be matched to them.
    [Fact]
    public async Task A_registration_of_example_1_leaves_its_figures_to_recall_and_an_audit_naming_each_loan()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var email = LiveOnboardingHost.NextEmail();
        Guid[] loanIds = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        var personId = await RegisterAsync(host, LiveOnboardingHost.NextPhone(), email, "4000000", loanIds);

        var recalled = await ResultAsync(host, await SessionAsync(personId, email));

        Assert.Equal(HttpStatusCode.OK, recalled.Status);
        Assert.Equal(SpecExampleFigures.One, recalled.Figures);
        Assert.Equal(SubmittedGoalKinds, recalled.GoalKinds.Order(StringComparer.Ordinal));
        Assert.Equal(loanIds, await AuditedLoanIdsAsync(personId));
    }

    // Paired with the case above, which recalls a run through the same registration with a value.
    [Fact]
    public async Task A_registration_with_no_estimated_value_is_accepted_and_stores_no_run_to_recall()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var email = LiveOnboardingHost.NextEmail();
        Guid[] loanIds = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        var personId = await RegisterAsync(host, LiveOnboardingHost.NextPhone(), email, "null", loanIds);

        var recalled = await ResultAsync(host, await SessionAsync(personId, email));

        Assert.Equal((HttpStatusCode.OK, null), (recalled.Status, recalled.Figures));
        Assert.Equal(SubmittedGoalKinds, recalled.GoalKinds.Order(StringComparer.Ordinal));
        Assert.Equal(0, await RunCountOfAsync(personId));
    }

    [Fact]
    public async Task A_customer_who_never_registered_a_case_still_recalls_nothing()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var person = await database.NewPersonAsync(Cancellation);
        var email = await EmailOfAsync(person.AuthUserId);

        var recalled = await ResultAsync(host, HarnessTenant.TokenFor(person.AuthUserId, email));

        Assert.Equal(HttpStatusCode.OK, recalled.Status);
        Assert.Null(recalled.Figures);
        Assert.Empty(recalled.GoalKinds);
    }

    private Task<int> RunCountOfAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().CalculatorRuns
            .CountAsync(run => run.PersonId == personId, Cancellation));

    /// <summary>The email a signed-up harness user carries, read back off its person row.</summary>
    /// <exception cref="InvalidOperationException">The provisioner left the address unwritten.</exception>
    private Task<string> EmailOfAsync(Guid authUserId) =>
        database.QueryAsServiceRole(services => Task.FromResult(services.Context().People
            .Where(person => person.AuthUserId == authUserId)
            .Select(person => person.Email)
            .Single()
            ?? throw new InvalidOperationException($"No email was mirrored onto the person of '{authUserId}'.")));

    /// <summary>Walks both registration steps and answers with the person they left behind.</summary>
    /// <param name="estimatedValue">The property's value as raw JSON, so a case can send none.</param>
    private async Task<Guid> RegisterAsync(
        LiveOnboardingHost host,
        string phone,
        string email,
        string estimatedValue,
        IReadOnlyList<Guid> loanIds)
    {
        using var start = host.Proved(
            HttpMethod.Post, CreateAccountPath, phone, Body(phone, email, estimatedValue, loanIds));
        using var started = await host.Client.SendAsync(start, Cancellation);

        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);

        using var payload = JsonDocument.Parse(await started.Content.ReadAsStringAsync(Cancellation));
        var flowId = payload.RootElement.GetProperty("flowId").GetGuid();
        var personId = await database.QueryAsServiceRole(services => services.Context().AuthFlows
            .AsNoTracking()
            .Where(flow => flow.Id == flowId)
            .Select(flow => flow.PersonId)
            .SingleAsync(Cancellation));

        using var confirm = host.Proved(
            HttpMethod.Post,
            ConfirmAccountPath,
            phone,
            $$"""{"flowId":"{{flowId}}","code":"12345678"}""");
        using var confirmed = await host.Client.SendAsync(confirm, Cancellation);

        Assert.Equal(HttpStatusCode.Created, confirmed.StatusCode);

        return personId;
    }

    /// <summary>A harness-tenant token for the account the registration created; real tenant tokens are covered by the live tests.</summary>
    private async Task<string> SessionAsync(Guid personId, string email)
    {
        var authUserId = await database.QueryAsServiceRole(services => Task.FromResult(services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.AuthUserId!.Value)
            .Single()));

        return HarnessTenant.TokenFor(authUserId, email);
    }

    /// <summary>What <c>GET /onboarding/result</c> answered.</summary>
    private static async Task<RecalledResult> ResultAsync(LiveOnboardingHost host, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ResultPath);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {accessToken}");

        using var response = await host.Client.SendAsync(request, Cancellation);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        using var payload = JsonDocument.Parse(body);
        var result = payload.RootElement.GetProperty("result");

        return new RecalledResult(
            response.StatusCode,
            result.ValueKind is JsonValueKind.Null ? null : FiguresOf(result),
            [.. payload.RootElement.GetProperty("goals").EnumerateArray().Select(kind => kind.GetString()!)]);
    }

    /// <summary>The loan ids the person's newest onboarding run audited, in the order it took the loans.</summary>
    private async Task<IReadOnlyList<Guid>> AuditedLoanIdsAsync(Guid personId)
    {
        var (_, input) = await database.NewestAuditAsync(personId, CalculatorKeys.Onboarding, Cancellation);
        using var audit = JsonDocument.Parse(input);

        return [.. audit.RootElement.GetProperty("loans").EnumerateArray().Select(loan => loan.GetProperty("loanId").GetGuid())];
    }

    /// <summary>
    /// Read out into a record because the <see cref="JsonElement"/> belongs to a <see cref="JsonDocument"/>
    /// disposed with the response, and reading it later throws <see cref="ObjectDisposedException"/>.
    /// </summary>
    private static RefinancingFigures FiguresOf(JsonElement result) =>
        new()
        {
            CurrentMonthlyPayment = result.GetProperty("currentMonthlyPayment").GetDecimal(),
            NewMonthlyPayment = result.GetProperty("newMonthlyPayment").GetDecimal(),
            MonthlySavings = result.GetProperty("monthlySavings").GetDecimal(),
            YearlySavings = result.GetProperty("yearlySavings").GetDecimal(),
            DebtReduction = result.GetProperty("debtReduction").GetDecimal(),
            FreeEquity = result.GetProperty("freeEquity").GetDecimal(),
            LoanToValue = result.GetProperty("loanToValue").GetDecimal(),
        };

    /// <summary>One registration request: the spec's example 1, three loans on a public valuation in postcode 5000.</summary>
    private static string Body(string phone, string email, string estimatedValue, IReadOnlyList<Guid> loanIds) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $$"""
            {
              "property": {
                "address": "Vestergade 2", "zipCode": 5000, "city": "Odense C",
                "propertyType": "Villa", "squareMeters": 140,
                "estimatedValue": {{estimatedValue}}, "estimatedValueSignal": "public_valuation", "bbrNumber": "BBR-12345678"
              },
              "goals": [{ "kind": "renovation" }, { "kind": "other", "freeText": "Ny carport" }],
              "loans": [
                { "id": "{{loanIds[0]}}", "category": "realkredit", "remainingDebt": 1800000, "interestRate": 5,
                  "remainingTermYears": 25, "rateType": "fast", "repayment": "afdrag" },
                { "id": "{{loanIds[1]}}", "category": "realkredit", "remainingDebt": 400000, "interestRate": 4.2,
                  "remainingTermYears": 20, "rateType": "variabel", "repayment": "afdragsfri" },
                { "id": "{{loanIds[2]}}", "category": "banklaan", "remainingDebt": 250000, "interestRate": 7.5,
                  "remainingTermYears": 10, "rateType": "variabel", "repayment": "afdrag" }
              ],
              "contact": {
                "firstName": "Test", "lastName": "Bruger", "email": "{{email}}",
                "phone": "{{phone}}",
                "consents": [{ "consentType": "customer_service_communication", "granted": true }]
              }
            }
            """);

    /// <param name="Status">The status the read answered with.</param>
    /// <param name="Figures">The run's figures, or null where the contract's result is null.</param>
    /// <param name="GoalKinds">The goal kinds, in the order the response lists them.</param>
    private sealed record RecalledResult(HttpStatusCode Status, RefinancingFigures? Figures, IReadOnlyList<string> GoalKinds);
}
