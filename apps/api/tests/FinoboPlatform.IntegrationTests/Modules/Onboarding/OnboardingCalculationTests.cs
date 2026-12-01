using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Onboarding;

/// <summary>The calculation step against real Postgres, where the case it stores is the subject.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class OnboardingCalculationTests(PlatformDatabaseFixture database)
{
    private const string CalculatePath = "/onboarding/calculate";

    private const decimal PropertyValue = 3_200_000m;

    private const int Postcode = 2300;

    private const string OneMortgage = """
        [{
          "category": "realkredit", "remainingDebt": 2500000, "interestRate": 4.5,
          "remainingTermYears": 25, "rateType": "fast", "repayment": "afdrag"
        }]
        """;

    // Unlike debts, which key the comparison, and unlike rates, terms and payments, so no two loans cost the same each month.
    private const string LoansOfFourKinds = """
        [
          { "category": "realkredit", "remainingDebt": 2000000, "interestRate": 4.5, "remainingTermYears": 25,
            "rateType": "fast", "repayment": "afdrag" },
          { "category": "banklaan", "remainingDebt": 300000, "interestRate": 6.5, "remainingTermYears": 10,
            "rateType": "variabel", "repayment": "afdrag" },
          { "category": "car", "remainingDebt": 150000, "interestRate": 7.9, "monthlyPayment": 3000 },
          { "category": "student", "remainingDebt": 80000, "interestRate": 4, "monthlyPayment": 812.6 }
        ]
        """;

    // 150,000 at 7.9 % costs 987.50 a month in interest alone.
    private const string CarLoanNeverRepaid = """
        [{ "category": "car", "remainingDebt": 150000, "interestRate": 7.9, "monthlyPayment": 500 }]
        """;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Calculation_stores_the_case_on_a_person_with_no_login_or_contact_in_a_household_of_the_size_sent_until_the_proof_expires()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        // Whole seconds, as the proof carries its expiry.
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds());

        var caseId = await CalculateAsync(host, Body(), expiresAt);

        Assert.Equal(
            new CaseRows(AuthUserLinked: false, null, null, null, null, expiresAt.UtcDateTime, Adults: 2, Children: 3, 1, 1, 1, 1, 1, 0, 0),
            await CaseRowsAsync(caseId));
    }

    // The body's property estimate is 3,500,000 avm, so equal figures here are the calculated ones.
    [Fact]
    public async Task Calculation_stores_the_valuation_its_run_took_rather_than_the_propertys_estimate()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);

        var caseId = await CalculateAsync(host, Body());
        var (value, postcode, valueSource) = await database.NewestPropertyInputAsync(
            caseId, CalculatorKeys.Onboarding, Cancellation);

        Assert.Equal((PropertyValue, Postcode, PropertyValueSources.UserInput), (value, postcode, valueSource));
        Assert.Equal((value, valueSource), await StoredValuationAsync(caseId));
    }

    [Fact]
    public async Task Two_calculations_sending_the_same_loan_id_each_store_a_case_of_their_own()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var loanId = Guid.NewGuid();
        var body = JsonNode.Parse(Body())!;
        body["loans"]![0]!["id"] = loanId;

        var firstCaseId = await CalculateAsync(host, body.ToJsonString());
        var secondCaseId = await CalculateAsync(host, body.ToJsonString());

        Assert.NotEqual(firstCaseId, secondCaseId);
        Assert.Equal(0, await LoanCountAsync(loanId));
    }

    [Theory]
    [InlineData(1, "SJF Bank", "Sparekassen Sjælland-Fyn")]
    [InlineData(2, "SJF Bank", "Sparekassen Sjælland-Fyn")]
    [InlineData(2, null, null)]
    public async Task Calculation_stores_the_banks_HubSpot_value_on_every_adult_and_no_child_and_the_expenses_on_the_household(
        int adults,
        string? bank,
        string? storedBank)
    {
        await database.InScopeAsync<IBankRepository>(banks => banks.ReplaceAsync(
            [new BankOption("SJF Bank", "Sparekassen Sjælland-Fyn")], DateTimeOffset.UtcNow, Cancellation));
        await using var host = await LiveOnboardingHost.StartAsync(database);
        decimal? expenses = bank is null ? null : 12_500m;
        var body = JsonNode.Parse(Body())!;
        body["household"] = new JsonObject { ["adults"] = adults, ["children"] = 2 };
        body["bank"] = bank;
        body["fixedMonthlyExpenses"] = expenses;

        var caseId = await CalculateAsync(host, body.ToJsonString());

        var (adultBanks, childBanks, storedExpenses) = await StoredBanksAndFixedMonthlyExpensesAsync(caseId);
        Assert.Equal(Enumerable.Repeat(storedBank, adults), adultBanks);
        Assert.Equal([null, null], childBanks);
        Assert.Equal(expenses, storedExpenses);
    }

    [Fact]
    public async Task Calculation_stores_each_adults_salary_with_its_net()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var body = JsonNode.Parse(Body())!;
        body["household"] = new JsonObject { ["adults"] = 2, ["children"] = 1 };
        body["income"] = new JsonObject { ["firstAdultGrossMonthlySalary"] = 35_000m, ["secondAdultGrossMonthlySalary"] = 19_600m };

        var caseId = await CalculateAsync(host, body.ToJsonString());

        (decimal, decimal)[] expected = [(35_000m, 23_439m), (19_600m, 13_767m)];
        Assert.Equal(expected, await StoredIncomesAsync(caseId));
    }

    [Fact]
    public async Task Calculation_stores_on_each_loan_row_the_monthly_payment_the_engine_worked_out_for_it()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);

        var caseId = await CalculateAsync(host, Body(LoansOfFourKinds));
        var stored = await StoredPaymentsAsync(caseId);

        Assert.Equal(await EnginePaymentsAsync(caseId), stored);

        // The car and student loans are priced at their stated payments, rounded as every shown figure is.
        Assert.Equal((3_000m, 813m), (stored[150_000m], stored[80_000m]));

        // 3,000 a month repays the car loan in about 5.1 years, and 812.60 the student loan in about 10.
        Assert.Equal(
            new Dictionary<decimal, int?> { [2_000_000m] = 25, [300_000m] = 10, [150_000m] = 5, [80_000m] = 10 },
            await StoredTermsAsync(caseId));
    }

    [Fact]
    public async Task A_car_loan_whose_payment_never_repays_it_still_calculates_and_stores_no_term()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);

        var caseId = await CalculateAsync(host, Body(CarLoanNeverRepaid));
        var loan = await database.QueryAsServiceRole(services => services.Context().Loans
            .AsNoTracking()
            .SingleAsync(row => row.People.Any(owner => owner.Id == caseId), Cancellation));

        Assert.Null(loan.RemainingTermYears);
        Assert.Equal(500m, loan.MonthlyPayment);
    }

    /// <summary>Sends one calculation and answers the case id it stored.</summary>
    private static async Task<Guid> CalculateAsync(LiveOnboardingHost host, string body, DateTimeOffset? expiresAt = null)
    {
        using var request = host.Proved(HttpMethod.Post, CalculatePath, LiveOnboardingHost.NextPhone(), body, expiresAt);
        using var response = await host.Client.SendAsync(request, Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        return payload.RootElement.GetProperty("caseId").GetGuid();
    }

    /// <summary>The case's one property carries one valuation.</summary>
    private Task<(decimal Value, string? Source)> StoredValuationAsync(Guid personId) =>
        database.QueryAsServiceRole(async services =>
        {
            var valuation = await services.Context().PropertyValues
                .AsNoTracking()
                .SingleAsync(row => row.Property.People.Any(owner => owner.Id == personId), Cancellation);

            return (valuation.Value, (string?)valuation.Source);
        });

    /// <summary>The bank on each adult and each child of the person's household, and the household's expenses.</summary>
    private Task<(List<string?> AdultBanks, List<string?> ChildBanks, decimal? Expenses)> StoredBanksAndFixedMonthlyExpensesAsync(
        Guid personId) =>
        database.QueryAsServiceRole(async services =>
        {
            var household = await services.Context().Households
                .AsNoTracking()
                .Where(household => household.People.Any(member => member.Id == personId))
                .Select(household => new
                {
                    household.FixedMonthlyExpenses,
                    Members = household.People.Select(member => new { member.IsChild, member.CurrentBank }).ToList(),
                })
                .SingleAsync(Cancellation);

            return (
                household.Members.Where(member => !member.IsChild).Select(member => member.CurrentBank).ToList(),
                household.Members.Where(member => member.IsChild).Select(member => member.CurrentBank).ToList(),
                household.FixedMonthlyExpenses);
        });

    /// <summary>The gross and net on every income row in the person's household, the person's first.</summary>
    private Task<List<(decimal Gross, decimal Net)>> StoredIncomesAsync(Guid personId) =>
        database.QueryAsServiceRole(async services =>
        {
            var incomes = await services.Context().Economies
                .AsNoTracking()
                .Where(income => income.Person.Household!.People.Any(member => member.Id == personId))
                .OrderBy(income => income.PersonId != personId)
                .Select(income => new { income.GrossIncomeMonthly, income.NetIncomeMonthly })
                .ToListAsync(Cancellation);

            return incomes.Select(income => (income.GrossIncomeMonthly, income.NetIncomeMonthly)).ToList();
        });

    // The audit's loan ids come from the same pairing as the stored rows, so each request loan's own debt is the key.
    /// <summary>What the person's one run's engine result says each loan costs, by its debt, rounded as the run's figures are.</summary>
    private Task<Dictionary<decimal, decimal?>> EnginePaymentsAsync(Guid personId) =>
        database.QueryAsServiceRole(async services =>
        {
            var audit = await services.Context().CalculatorAudits
                .AsNoTracking()
                .SingleAsync(row => row.Run.PersonId == personId, Cancellation);

            using var input = JsonDocument.Parse(audit.Input);
            using var output = JsonDocument.Parse(audit.Output);
            var payments = output.RootElement.GetProperty("current").GetProperty("loanMonthlyPayments");

            return input.RootElement.GetProperty("loans").EnumerateArray()
                .Select((loan, position) => (
                    Debt: loan.GetProperty("loan").GetProperty("remainingDebt").GetDecimal(),
                    Payment: payments[position].GetDecimal()))
                .ToDictionary(loan => loan.Debt, loan => (decimal?)DisplayRounding.Nearest(loan.Payment));
        });

    private Task<Dictionary<decimal, decimal?>> StoredPaymentsAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().Loans
            .Where(loan => loan.People.Any(owner => owner.Id == personId))
            .ToDictionaryAsync(loan => loan.RemainingDebt ?? 0m, loan => loan.MonthlyPayment, Cancellation));

    private Task<Dictionary<decimal, int?>> StoredTermsAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().Loans
            .Where(loan => loan.People.Any(owner => owner.Id == personId))
            .ToDictionaryAsync(loan => loan.RemainingDebt ?? 0m, loan => loan.RemainingTermYears, Cancellation));

    private Task<int> LoanCountAsync(Guid loanId) =>
        database.QueryAsServiceRole(services => services.Context().Loans
            .CountAsync(loan => loan.Id == loanId, Cancellation));

    /// <summary>One query over the person's own navigations, as <c>service_role</c>.</summary>
    private Task<CaseRows> CaseRowsAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .AsNoTracking()
            .Where(person => person.Id == personId)
            .Select(person => new CaseRows(
                person.AuthUserId != null,
                person.Email,
                person.Phone,
                person.FirstName,
                person.LastName,
                person.ClaimExpiresAt,
                person.Household!.People.Count(member => !member.IsChild),
                person.Household!.People.Count(member => member.IsChild),
                person.Properties.Count,
                person.Properties.SelectMany(property => property.PropertyValues).Count(),
                person.Goals.Count,
                person.Loans.Count,
                person.CalculatorRuns.Count(run => run.CalculatorKey == CalculatorKeys.Onboarding),
                person.ConsentEvents.Count,
                person.AuthFlows.Count))
            .SingleAsync(Cancellation));

    /// <summary>
    /// A corrected value calculated as <c>user_input</c>, one goal, the loans and a household of two adults and three
    /// children, without marketing consent so nothing is queued for HubSpot.
    /// </summary>
    private static string Body(string loans = OneMortgage) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $$"""
            {
              "propertyValue": {{PropertyValue}}, "valueSource": "{{PropertyValueSources.UserInput}}",
              "loans": {{loans}},
              "email": "{{LiveOnboardingHost.NextEmail()}}",
              "consents": [{ "consentType": "customer_service_communication", "granted": true }],
              "property": {
                "address": "Njalsgade 21", "zipCode": {{Postcode}}, "city": "København S",
                "propertyType": "Ejerlejlighed", "squareMeters": 95,
                "estimatedValue": 3500000, "estimatedValueSignal": "avm", "bbrNumber": "BBR-12345678"
              },
              "goals": [{ "kind": "renovation" }],
              "household": { "adults": 2, "children": 3 }
            }
            """);

    /// <summary>What one calculation left in the database for its person.</summary>
    /// <param name="AuthUserLinked">Whether the person points at an auth user.</param>
    /// <param name="ClaimExpiresAt">Until when the case may be claimed.</param>
    /// <param name="Adults">Adults in the person's household, the person included.</param>
    /// <param name="Properties">Property links.</param>
    /// <param name="Valuations">Valuations under those properties.</param>
    /// <param name="Goals">Goal rows.</param>
    /// <param name="Loans">Loan links.</param>
    /// <param name="OnboardingRuns">Calculator runs stamped <c>onboarding</c>.</param>
    /// <param name="ConsentEvents">Consent events, which wait for create-account.</param>
    /// <param name="AuthFlows">Registrations, which wait for create-account.</param>
    private sealed record CaseRows(
        bool AuthUserLinked,
        string? Email,
        string? Phone,
        string? FirstName,
        string? LastName,
        DateTime? ClaimExpiresAt,
        int Adults,
        int Children,
        int Properties,
        int Valuations,
        int Goals,
        int Loans,
        int OnboardingRuns,
        int ConsentEvents,
        int AuthFlows);
}
