using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Email;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;
using HouseholdEntity = FinoboPlatform.Infrastructure.Persistence.Entities.Household;

namespace FinoboPlatform.IntegrationTests.Modules.Household;

/// <summary>
/// Household provisioning against real Postgres: what signup leaves behind, what a
/// second call to the same function does to it, and what <c>GET /household</c> reads
/// back once the funnel has run. Nothing here is scripted — the contract suite fakes
/// the read, so only a real database shows that the household the repository
/// provisions on signup is the one the read serves.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class HouseholdProvisioningTests(PlatformDatabaseFixture database)
{
    private const string CreateAccountPath = "/onboarding/create-account";

    private const string ConfirmAccountPath = "/onboarding/confirm-account";

    private const string HouseholdPath = "/household";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_account_leaves_a_household_that_get_household_reads_back()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var phone = LiveOnboardingHost.NextPhone();
        var email = LiveOnboardingHost.NextEmail();

        var personId = await RegisterAsync(host, phone, email);
        var accessToken = HarnessTenant.TokenFor(await AuthUserOfAsync(personId), email);

        using var response = await GetHouseholdAsync(host, accessToken);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var payload = JsonDocument.Parse(body);
        var root = payload.RootElement;
        var adult = Assert.Single(root.GetProperty("adults").EnumerateArray());

        Assert.Equal(personId, adult.GetProperty("id").GetGuid());
        Assert.True(adult.GetProperty("is_self").GetBoolean());
        Assert.True(adult.GetProperty("has_login").GetBoolean());
        // save_contact_with_consents runs before create-account answers, so the
        // signup contact's name is on the row by the time this read happens.
        Assert.Equal("Test", adult.GetProperty("first_name").GetString());
        Assert.Equal("Bruger", adult.GetProperty("last_name").GetString());
        Assert.Empty(root.GetProperty("children").EnumerateArray());
        // PLAT-400 slice 1: the key always publishes; the read joins a live invite from slice 3.
        Assert.True(root.TryGetProperty("invite", out var invite));
        Assert.Equal(JsonValueKind.Null, invite.ValueKind);
    }

    [Fact]
    public async Task Get_household_provisions_one_adult_when_the_person_has_none()
    {
        var person = await database.NewPersonAsync(Cancellation);
        await using var services = database.Scope();
        var service = new HouseholdService(
            services.ServiceProvider.GetRequiredService<IHouseholdRepository>(),
            new UnconfiguredEmailClient(NullLogger<UnconfiguredEmailClient>.Instance),
            new PlusAddressPolicy(PlusAddressMode.RefuseAll),
            inviteLandingUrl: null);

        var first = await service.GetHouseholdAsync(person.AuthUserId, Cancellation);
        var second = await service.GetHouseholdAsync(person.AuthUserId, Cancellation);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(person.PersonId, Assert.Single(first.Adults).PersonId);
        Assert.Empty(first.Children);
    }

    [Fact]
    public async Task Provisioning_the_same_person_twice_leaves_one_household()
    {
        var person = await database.NewPersonAsync(Cancellation);

        await using var services = database.Scope();
        var repository = services.ServiceProvider.GetRequiredService<IHouseholdRepository>();

        var first = await repository.CreateAsync(
            person.PersonId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);
        var second = await repository.CreateAsync(
            person.PersonId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);

        Assert.Equal(first, second);
        Assert.Equal(1, await HouseholdRowCountAsync(first));
        Assert.Equal(1, await MembersOfAsync(first));
    }

    [Fact]
    public async Task Provisioning_clamps_counts_and_inserts_the_extra_members()
    {
        var person = await database.NewPersonAsync(Cancellation);

        await using var services = database.Scope();
        var repository = services.ServiceProvider.GetRequiredService<IHouseholdRepository>();

        var householdId = await repository.CreateAsync(
            person.PersonId, adults: 9, children: 15, HouseholdEconomy.None, Cancellation);

        Assert.Equal(1, await HouseholdRowCountAsync(householdId));
        Assert.Equal(2, await MembersOfAsync(householdId, isChild: false));
        Assert.Equal(10, await MembersOfAsync(householdId, isChild: true));
    }

    [Fact]
    public async Task Provisioning_without_a_bank_keeps_the_bank_the_person_already_has()
    {
        var person = await database.NewPersonAsync(Cancellation);
        await database.ModifyAsServiceRole(
            context => context.People
                .Where(row => row.Id == person.PersonId)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.CurrentBank, "Sparekassen Sjælland-Fyn"), Cancellation),
            Cancellation);

        await using var services = database.Scope();
        var repository = services.ServiceProvider.GetRequiredService<IHouseholdRepository>();

        await repository.CreateAsync(
            person.PersonId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);

        Assert.Equal("Sparekassen Sjælland-Fyn", await BankOfAsync(person.PersonId));
    }

    [Theory]
    [InlineData("1000000.01")]
    [InlineData("-0.01")]
    public async Task The_constraint_refuses_fixed_monthly_expenses_outside_0_to_1_000_000(string expenses)
    {
        var refusal = await Assert.ThrowsAsync<DbUpdateException>(() => database.AddAsServiceRole(
            context => context.Households.Add(new HouseholdEntity
            {
                Id = Guid.NewGuid(),
                FixedMonthlyExpenses = decimal.Parse(expenses, CultureInfo.InvariantCulture),
            }),
            Cancellation));

        var postgres = Assert.IsType<PostgresException>(refusal.InnerException);
        Assert.Equal(("23514", "household_fixed_monthly_expenses_chk"), (postgres.SqlState, postgres.ConstraintName));
    }

    [Fact]
    public async Task Linking_a_second_adult_onto_a_one_adult_household_leaves_two_adults()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var phone = LiveOnboardingHost.NextPhone();
        var email = LiveOnboardingHost.NextEmail();

        var personId = await RegisterAsync(host, phone, email);
        var accessToken = HarnessTenant.TokenFor(await AuthUserOfAsync(personId), email);

        using var response = await LinkPersonAsync(host, accessToken, """{"is_child":false}""");
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var payload = JsonDocument.Parse(body);
        Assert.Equal(2, payload.RootElement.GetProperty("adults").GetArrayLength());
        Assert.Equal(0, await AdultsWithEconomyAsync(await HouseholdIdOfAsync(personId)));
    }

    [Fact]
    public async Task Linking_a_third_adult_is_a_conflict()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var phone = LiveOnboardingHost.NextPhone();
        var email = LiveOnboardingHost.NextEmail();

        var personId = await RegisterAsync(host, phone, email);
        var accessToken = HarnessTenant.TokenFor(await AuthUserOfAsync(personId), email);

        using var first = await LinkPersonAsync(host, accessToken, """{"is_child":false}""");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var second = await LinkPersonAsync(host, accessToken, """{"is_child":false}""");

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    private Task<int> HouseholdRowCountAsync(Guid householdId) =>
        database.QueryAsServiceRole(
            services => services.Context().Households.CountAsync(row => row.Id == householdId, Cancellation));

    private Task<int> MembersOfAsync(Guid householdId) =>
        database.QueryAsServiceRole(
            services => services.Context().People.CountAsync(row => row.HouseholdId == householdId, Cancellation));

    private Task<int> MembersOfAsync(Guid householdId, bool isChild) =>
        database.QueryAsServiceRole(
            services => services.Context().People.CountAsync(
                row => row.HouseholdId == householdId && row.IsChild == isChild,
                Cancellation));

    private Task<Guid> AuthUserOfAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.AuthUserId!.Value)
            .SingleAsync(Cancellation));

    private Task<string?> BankOfAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.CurrentBank)
            .SingleAsync(Cancellation));

    private Task<Guid> HouseholdIdOfAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.HouseholdId!.Value)
            .SingleAsync(Cancellation));

    /// <summary>How many adults in the household carry at least one <c>platform.economy</c> row.</summary>
    private Task<int> AdultsWithEconomyAsync(Guid householdId) =>
        database.QueryAsServiceRole(services => services.Context().People.CountAsync(
            row => row.HouseholdId == householdId && !row.IsChild && row.Economies.Any(),
            Cancellation));

    /// <summary>Walks both registration steps and answers with the person they left behind.</summary>
    private async Task<Guid> RegisterAsync(LiveOnboardingHost host, string phone, string email)
    {
        using var start = host.Proved(HttpMethod.Post, CreateAccountPath, phone, Body(phone, email));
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

    /// <summary>A real access token's <c>POST /household/link</c>, against the running host.</summary>
    private static Task<HttpResponseMessage> LinkPersonAsync(LiveOnboardingHost host, string accessToken, string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/household/link");
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {accessToken}");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        return host.Client.SendAsync(request, Cancellation);
    }

    private static async Task<HttpResponseMessage> GetHouseholdAsync(LiveOnboardingHost host, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, HouseholdPath);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {accessToken}");

        return await host.Client.SendAsync(request, Cancellation);
    }

    /// <summary>One registration request, carrying the single loan every onboarding fixture needs.</summary>
    private static string Body(string phone, string email) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $$"""
            {
              "property": {
                "address": "Njalsgade 21", "zipCode": 2300, "city": "København S",
                "propertyType": "Ejerlejlighed", "squareMeters": 95,
                "estimatedValue": 3500000, "estimatedValueSignal": "last_sale", "bbrNumber": "BBR-12345678"
              },
              "goals": [{ "kind": "renovation" }],
              "loans": [{
                "category": "realkredit", "remainingDebt": 2500000, "interestRate": 4.5,
                "remainingTermYears": 25, "rateType": "fast", "repayment": "afdrag"
              }],
              "contact": {
                "firstName": "Test", "lastName": "Bruger", "email": "{{email}}",
                "phone": "{{phone}}",
                "consents": [{ "consentType": "customer_service_communication", "granted": true }]
              }
            }
            """);
}
