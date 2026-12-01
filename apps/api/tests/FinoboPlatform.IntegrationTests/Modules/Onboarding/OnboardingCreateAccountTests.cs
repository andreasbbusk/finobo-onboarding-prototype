using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;
using HouseholdInviteRow = FinoboPlatform.Infrastructure.Persistence.Entities.HouseholdInvite;
using HouseholdRow = FinoboPlatform.Infrastructure.Persistence.Entities.Household;
using PersonRow = FinoboPlatform.Infrastructure.Persistence.Entities.Person;

namespace FinoboPlatform.IntegrationTests.Modules.Onboarding;

/// <summary>The registration pair against real Postgres, where the write gate is the subject.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class OnboardingCreateAccountTests(PlatformDatabaseFixture database)
{
    private const string CreateAccountPath = "/onboarding/create-account";

    private const string ConfirmAccountPath = "/onboarding/confirm-account";

    /// <summary>The length the provider mails.</summary>
    private const string Code = "12345678";

    private const string GateRefusal = "person is not writable for onboarding";

    private const string InsufficientPrivilege = "42501";

    private const string SubmittedRepayment = "afdragsfri";

    private const string SubmittedSignal = PropertyValueSignals.LastSale;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_account_persists_the_whole_case_against_a_person_with_no_login()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var phone = LiveOnboardingHost.NextPhone();
        var email = LiveOnboardingHost.NextEmail();

        var personId = await PersistedAsync(host, phone, email);
        var stored = await StoredCaseAsync(personId);

        Assert.Equal(
            new StoredCase("Test", email, phone, AuthUserLinked: false, 1, 1, 1, 1, 1, 1, IsChild: false, 1),
            stored);
    }

    [Fact]
    public async Task Create_account_provisions_the_adults_and_children_the_caller_sent()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var household = new JsonObject { ["adults"] = 2, ["children"] = 2 };

        var personId = await PersistedAsync(
            host, LiveOnboardingHost.NextPhone(), LiveOnboardingHost.NextEmail(), household);

        Assert.Equal((2, 2), await HouseholdSizeAsync(personId));
    }

    [Fact]
    public async Task Confirm_account_registers_a_signup_whose_household_holds_placeholder_members()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var household = new JsonObject { ["adults"] = 2, ["children"] = 1 };

        var (personId, accountId) = await RegisterAsync(
            host, LiveOnboardingHost.NextPhone(), LiveOnboardingHost.NextEmail(), household);

        Assert.Equal(accountId, await StoredAuthUserAsync(personId));
    }

    [Fact]
    public async Task Confirm_account_links_the_account_to_the_case_the_persist_step_left()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var phone = LiveOnboardingHost.NextPhone();
        var email = LiveOnboardingHost.NextEmail();

        var (personId, _) = await RegisterAsync(host, phone, email);
        var stored = await StoredCaseAsync(personId);

        Assert.Equal(
            new StoredCase("Test", email, phone, AuthUserLinked: true, 1, 1, 1, 1, 1, 1, IsChild: false, 1),
            stored);
        Assert.Equal(host.Tenant.IssuedAccountId, await StoredAuthUserAsync(personId));
    }

    // The name must come from the persisted person row, not from the confirmation request.
    [Fact]
    public async Task Confirm_account_names_the_new_account_after_the_person_the_case_was_written_for()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);

        var (_, accountId) = await RegisterAsync(host, LiveOnboardingHost.NextPhone(), LiveOnboardingHost.NextEmail());

        Assert.Equal([(accountId, new AccountName("Test", "Bruger"))], host.Tenant.Named);
    }

    [Fact]
    public async Task Confirm_account_finishes_the_registration_with_a_password_the_tenants_rule_accepts()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);

        await RegisterAsync(host, LiveOnboardingHost.NextPhone(), LiveOnboardingHost.NextEmail());

        Assert.True(AuthFieldRules.MeetsPasswordPolicy(host.Tenant.IssuedPassword));
    }

    [Fact]
    public async Task Create_account_leaves_the_person_carrying_the_number_the_caller_submitted()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var phone = LiveOnboardingHost.NextPhone();

        var personId = await PersistedAsync(host, phone, LiveOnboardingHost.NextEmail());
        var stored = await StoredCaseAsync(personId);

        Assert.StartsWith("+", phone, StringComparison.Ordinal);
        Assert.Equal(phone, stored.Phone);
    }

    [Fact]
    public async Task Confirm_account_stamps_both_timestamps_on_the_person_it_registered()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var (personId, _) = await RegisterAsync(
            host, LiveOnboardingHost.NextPhone(), LiveOnboardingHost.NextEmail());

        var stamps = await StampsAsync(personId);

        Assert.NotNull(stamps.PhoneConfirmedAt);
        Assert.NotNull(stamps.OnboardingCompletedAt);
    }

    [Fact]
    public async Task An_unregistered_person_carries_neither_timestamp()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var stamps = await StampsAsync(person.PersonId);

        Assert.Null(stamps.PhoneConfirmedAt);
        Assert.Null(stamps.OnboardingCompletedAt);
    }

    [Fact]
    public async Task Confirm_account_closes_the_onboarding_write_window_behind_it()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var (personId, _) = await RegisterAsync(
            host, LiveOnboardingHost.NextPhone(), LiveOnboardingHost.NextEmail());

        var refusal = await Assert.ThrowsAsync<InternalErrorException>(
            () => WriteAgainAsync(host, personId));

        AssertRefusedByTheGate(refusal);
    }

    // Why the completion stamp is on the confirmation step (D127).
    [Fact]
    public async Task An_unconfirmed_registration_leaves_the_window_open_for_a_second_attempt()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);

        var personId = await PersistedAsync(
            host, LiveOnboardingHost.NextPhone(), LiveOnboardingHost.NextEmail());

        await WriteAgainAsync(host, personId);
    }

    [Fact]
    public async Task A_registration_that_already_completed_onboarding_cannot_write_at_all()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var person = await database.NewPersonAsync(Cancellation);

        // The same person, one write earlier, is writable — otherwise the refusal
        // below is equally satisfied by a subject that was never usable.
        await WriteAgainAsync(host, person.PersonId);
        await database.CompleteOnboardingAsync(person.PersonId, Cancellation);

        var refusal = await Assert.ThrowsAsync<InternalErrorException>(
            () => WriteAgainAsync(host, person.PersonId));

        AssertRefusedByTheGate(refusal);
    }

    [Fact]
    public async Task Create_account_persists_the_repayment_profile_the_caller_submitted()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);

        var personId = await PersistedAsync(
            host, LiveOnboardingHost.NextPhone(), LiveOnboardingHost.NextEmail());

        // The only test walking LoanInput to jsonb_to_recordset, which binds by key name, so a
        // misspelled "repayment" would be a silently NULL column.
        Assert.Equal(SubmittedRepayment, await StoredRepaymentAsync(personId));
    }

    [Fact]
    public async Task Create_account_persists_the_goal_kind_and_free_text_the_caller_submitted()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);

        var personId = await PersistedAsync(
            host, LiveOnboardingHost.NextPhone(), LiveOnboardingHost.NextEmail());
        var goal = await database.QueryAsServiceRole(services => services.Context().Goals
            .AsNoTracking()
            .SingleAsync(row => row.PersonId == personId, Cancellation));

        Assert.Equal((GoalKinds.Other, "Ny carport"), (goal.Kind, goal.FreeText));
    }

    [Fact]
    public async Task Create_account_stores_the_valuation_and_runs_the_calculator_under_the_submitted_signal()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);

        var personId = await PersistedAsync(
            host, LiveOnboardingHost.NextPhone(), LiveOnboardingHost.NextEmail());

        Assert.Equal(SubmittedSignal, await StoredValueSourceAsync(personId));
        Assert.Equal(
            (3_500_000m, 2300, SubmittedSignal),
            await database.NewestPropertyInputAsync(personId, CalculatorKeys.Onboarding, Cancellation));
    }

    [Fact]
    public async Task A_rolled_back_registration_leaves_the_person_and_its_onboarding_rows_behind()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var phone = LiveOnboardingHost.NextPhone();
        var email = LiveOnboardingHost.NextEmail();
        var (personId, _) = await RegisterAsync(host, phone, email);

        var authUserId = await StoredAuthUserAsync(personId);
        await ReleaseAsync(host, authUserId);
        var stored = await StoredCaseAsync(personId);

        // D143: the compensation detaches, and everything the wizard collected stays.
        Assert.Contains(authUserId, host.Tenant.Deleted);
        Assert.Equal(
            new StoredCase("Test", email, phone, AuthUserLinked: false, 1, 1, 1, 1, 1, 1, IsChild: false, 1),
            stored);
    }

    [Fact]
    public async Task A_second_onboarding_replaces_an_abandoned_signup_with_a_new_person()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var phone = LiveOnboardingHost.NextPhone();
        var email = LiveOnboardingHost.NextEmail();
        var abandonedId = await PersistedAsync(host, phone, email);

        var (personId, accountId) = await RegisterAsync(host, phone, email);
        var stored = await StoredCaseAsync(personId);

        Assert.NotEqual(abandonedId, personId);
        Assert.Equal(1, await PersonCountByEmailAsync(email));
        Assert.Equal(accountId, await StoredAuthUserAsync(personId));
        Assert.Equal((1, 1), (stored.Goals, stored.HouseholdMembers));
        Assert.Equal(1, await LiveLoanCountAsync(personId));
        Assert.Equal((1, 1), (stored.Properties, stored.Valuations));
    }

    [Fact]
    public async Task A_second_onboarding_removes_the_abandoned_signups_household_and_its_placeholder_members()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var phone = LiveOnboardingHost.NextPhone();
        var email = LiveOnboardingHost.NextEmail();
        var household = new JsonObject { ["adults"] = 2, ["children"] = 1 };
        var abandonedId = await PersistedAsync(host, phone, email, household);
        var (householdId, memberIds) = await HouseholdMembersAsync(abandonedId);

        var personId = await PersistedAsync(host, phone, email);

        // The caller and one placeholder adult and child, so the zero below is not an empty household.
        Assert.Equal(3, memberIds.Count);
        Assert.NotEqual(abandonedId, personId);
        Assert.Equal(0, await SurvivingRowsAsync(householdId, memberIds));
    }

    [Fact]
    public async Task An_abandoned_signup_on_another_number_is_kept_and_the_second_onboarding_is_a_bad_request()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var email = LiveOnboardingHost.NextEmail();
        var abandonedPhone = LiveOnboardingHost.NextPhone();
        var abandonedId = await PersistedAsync(host, abandonedPhone, email);
        var phone = LiveOnboardingHost.NextPhone();

        using var request = host.Proved(HttpMethod.Post, CreateAccountPath, phone, Body(phone, email));
        using var response = await host.Client.SendAsync(request, Cancellation);
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            OnboardingMessages.EmailAlreadyInUse,
            payload.RootElement.GetProperty("error").GetProperty("message").GetString());
        Assert.Equal(1, await PersonCountByEmailAsync(email));
        Assert.Equal(abandonedPhone, (await StoredCaseAsync(abandonedId)).Phone);
    }

    [Fact]
    public async Task A_member_linked_into_an_accounts_household_is_kept_and_their_own_onboarding_is_a_bad_request()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var email = LiveOnboardingHost.NextEmail();
        var phone = LiveOnboardingHost.NextPhone();
        var memberId = await LinkedMemberAsync(host, email, phone);

        using var request = host.Proved(HttpMethod.Post, CreateAccountPath, phone, Body(phone, email));
        using var response = await host.Client.SendAsync(request, Cancellation);
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            OnboardingMessages.EmailAlreadyInUse,
            payload.RootElement.GetProperty("error").GetProperty("message").GetString());
        Assert.Equal(memberId, await PersonIdByEmailAsync(email));
    }

    [Fact]
    public async Task The_abandoned_delete_judges_the_row_again_and_refuses_one_on_another_number()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var email = LiveOnboardingHost.NextEmail();
        var abandonedId = await PersistedAsync(host, LiveOnboardingHost.NextPhone(), email);
        await using var scope = host.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IOnboardingRepository>();

        // Past the service's own check, as a row that changed after the lookup would be.
        await Assert.ThrowsAsync<BadRequestException>(
            () => repository.DeleteAbandonedAsync(abandonedId, LiveOnboardingHost.NextPhone(), Cancellation));

        Assert.Equal(1, await PersonCountByEmailAsync(email));
        Assert.Equal(1, await LiveLoanCountAsync(abandonedId));
    }

    [Fact]
    public async Task A_revoked_invite_keeps_an_otherwise_abandoned_signup()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var phone = LiveOnboardingHost.NextPhone();
        var email = LiveOnboardingHost.NextEmail();
        var abandonedId = await PersistedAsync(host, phone, email);
        await NameOnRevokedInviteAsync(abandonedId);

        using var request = host.Proved(HttpMethod.Post, CreateAccountPath, phone, Body(phone, email));
        using var response = await host.Client.SendAsync(request, Cancellation);
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            OnboardingMessages.EmailAlreadyInUse,
            payload.RootElement.GetProperty("error").GetProperty("message").GetString());
        Assert.Equal(abandonedId, await PersonIdByEmailAsync(email));
        Assert.Equal(1, await InviteCountAsync(abandonedId));
    }

    [Fact]
    public async Task Signup_with_the_email_of_an_account_is_a_conflict()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var account = await database.NewPersonAsync(Cancellation);
        var email = await EmailOfAsync(account.PersonId);
        var phone = LiveOnboardingHost.NextPhone();

        using var request = host.Proved(HttpMethod.Post, CreateAccountPath, phone, Body(phone, email));
        using var response = await host.Client.SendAsync(request, Cancellation);
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(
            AuthModuleMessages.AccountAlreadyExists,
            payload.RootElement.GetProperty("error").GetProperty("message").GetString());
        Assert.Equal(1, await PersonCountByEmailAsync(email));
    }

    /// <summary>
    /// A member with this email and number, linked with no invite into a household whose owner has a
    /// login, so the household's login is all that keeps the row from reading as an abandoned signup.
    /// </summary>
    private async Task<Guid> LinkedMemberAsync(LiveOnboardingHost host, string email, string phone)
    {
        var owner = await database.NewPersonAsync(Cancellation);
        await using var scope = host.Services.CreateAsyncScope();
        var households = scope.ServiceProvider.GetRequiredService<IHouseholdRepository>();

        await households.CreateAsync(
            owner.PersonId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);

        return await households.LinkAsync(
            owner.AuthUserId,
            new HouseholdMember(
                IsChild: false, "Zed", "Linked", null, null, null, email, phone, IsPartTime: false, null, null),
            Cancellation);
    }

    /// <summary>The compensation, through the collaborator the saga uses.</summary>
    private static async Task ReleaseAsync(LiveOnboardingHost host, Guid accountId)
    {
        await using var scope = host.Services.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<Registration>().RollBackAsync(accountId);
    }

    /// <summary>
    /// The one write this suite makes on its own behalf: the goal replace, which is the
    /// cheapest of the four and carries the gate like the other three.
    /// </summary>
    private static async Task WriteAgainAsync(LiveOnboardingHost host, Guid personId)
    {
        await using var scope = host.Services.CreateAsyncScope();

        await scope.ServiceProvider
            .GetRequiredService<IOnboardingRepository>()
            .SaveGoalsAsync(personId, [new OnboardingGoal(GoalKind.Renovation, null)], Cancellation);
    }

    private static void AssertRefusedByTheGate(InternalErrorException refusal)
    {
        Assert.Equal(OnboardingMessages.CaseWriteFailed, refusal.Message);

        var refused = Assert.IsType<PostgresException>(refusal.InnerException);
        Assert.Equal(InsufficientPrivilege, refused.SqlState);
        Assert.Equal(GateRefusal, refused.MessageText);
    }

    /// <summary>The persist step alone: the case is written and the registration is open.</summary>
    private async Task<Guid> PersistedAsync(
        LiveOnboardingHost host,
        string phone,
        string email,
        JsonObject? household = null)
    {
        using var request = host.Proved(HttpMethod.Post, CreateAccountPath, phone, Body(phone, email, household));
        using var response = await host.Client.SendAsync(request, Cancellation);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var flowId = payload.RootElement.GetProperty("flowId").GetGuid();

        return await PersonOfAsync(flowId);
    }

    /// <summary>Both steps: the case is persisted and the account is linked to it.</summary>
    private async Task<(Guid PersonId, Guid AccountId)> RegisterAsync(
        LiveOnboardingHost host,
        string phone,
        string email,
        JsonObject? household = null)
    {
        using var start = host.Proved(HttpMethod.Post, CreateAccountPath, phone, Body(phone, email, household));
        using var started = await host.Client.SendAsync(start, Cancellation);

        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);

        using var payload = JsonDocument.Parse(await started.Content.ReadAsStringAsync(Cancellation));
        var flowId = payload.RootElement.GetProperty("flowId").GetGuid();
        var personId = await PersonOfAsync(flowId);

        using var confirm = host.Proved(
            HttpMethod.Post,
            ConfirmAccountPath,
            phone,
            $$"""{"flowId":"{{flowId}}","code":"{{Code}}"}""");
        using var confirmed = await host.Client.SendAsync(confirm, Cancellation);

        Assert.Equal(HttpStatusCode.Created, confirmed.StatusCode);

        using var granted = JsonDocument.Parse(await confirmed.Content.ReadAsStringAsync(Cancellation));

        return (personId, granted.RootElement.GetProperty("user").GetProperty("id").GetGuid());
    }

    private Task<int> PersonCountByEmailAsync(string email) =>
        database.QueryAsServiceRole(services => services.Context().People
            .CountAsync(person => person.Email == email, Cancellation));

    private Task<Guid> PersonIdByEmailAsync(string email) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Email == email)
            .Select(person => person.Id)
            .SingleAsync(Cancellation));

    private Task<int> InviteCountAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().HouseholdInvites
            .CountAsync(invite => invite.InvitedPersonId == personId, Cancellation));

    private Task NameOnRevokedInviteAsync(Guid invitedPersonId)
    {
        var now = DateTime.UtcNow;
        var householdId = Guid.NewGuid();
        var inviterId = Guid.NewGuid();

        return database.AddAsServiceRole(
            context =>
            {
                context.Households.Add(new HouseholdRow { Id = householdId });
                context.People.Add(new PersonRow
                {
                    Id = inviterId,
                    HouseholdId = householdId,
                    Email = $"{Guid.NewGuid():N}@example.com",
                });
                context.HouseholdInvites.Add(new HouseholdInviteRow
                {
                    HouseholdId = householdId,
                    InvitedByPersonId = inviterId,
                    InvitedPersonId = invitedPersonId,
                    TokenHash = ServiceTokenSecret.Hash(ServiceTokenSecret.Generate()),
                    CreatedAt = now,
                    ExpiresAt = now.AddDays(1),
                    RevokedAt = now,
                });
            },
            Cancellation);
    }

    private Task<int> LiveLoanCountAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .SelectMany(person => person.Loans)
            .CountAsync(loan => loan.DeletedAt == null, Cancellation));

    private Task<string> EmailOfAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.Email!)
            .SingleAsync(Cancellation));

    /// <summary>The person the open registration was written against, read out of the flow row.</summary>
    private Task<Guid> PersonOfAsync(Guid flowId) =>
        database.QueryAsServiceRole(services => services.Context().AuthFlows
            .AsNoTracking()
            .Where(flow => flow.Id == flowId)
            .Select(flow => flow.PersonId)
            .SingleAsync(Cancellation));

    /// <summary>One registration request, with <paramref name="household"/> where one is given.</summary>
    private static string Body(string phone, string email, JsonObject? household = null)
    {
        var body = JsonNode.Parse(CaseBody(phone, email))!.AsObject();
        if (household is not null)
        {
            body["household"] = household;
        }

        return body.ToJsonString();
    }

    /// <summary>
    /// The registration case. The property is the one the address module publishes, so this
    /// body also pins the two modules agreeing about <c>enrichedPropertySchema</c>.
    /// </summary>
    private static string CaseBody(string phone, string email) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $$"""
            {
              "property": {
                "address": "Njalsgade 21", "zipCode": 2300, "city": "København S",
                "propertyType": "Ejerlejlighed", "squareMeters": 95,
                "estimatedValue": 3500000, "estimatedValueSignal": "{{SubmittedSignal}}", "bbrNumber": "BBR-12345678"
              },
              "goals": [{ "kind": "other", "freeText": "Ny carport" }],
              "loans": [{
                "category": "realkredit", "remainingDebt": 2500000, "interestRate": 4.5,
                "remainingTermYears": 25, "rateType": "variabel", "repayment": "{{SubmittedRepayment}}",
                "variableSubtype": "F5"
              }],
              "contact": {
                "firstName": "Test", "lastName": "Bruger", "email": "{{email}}",
                "phone": "{{phone}}",
                "consents": [{ "consentType": "customer_service_communication", "granted": true }]
              }
            }
            """);

    /// <summary>The registration submits one loan, so the person owns exactly one row.</summary>
    private Task<string?> StoredRepaymentAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().Loans
            .AsNoTracking()
            .Where(loan => loan.People.Any(owner => owner.Id == personId))
            .Select(loan => loan.Repayment)
            .SingleAsync(Cancellation));

    /// <summary>The registration writes one property with one valuation, so the person owns exactly one.</summary>
    private Task<string> StoredValueSourceAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().PropertyValues
            .AsNoTracking()
            .Where(valuation => valuation.Property.People.Any(owner => owner.Id == personId))
            .Select(valuation => valuation.Source)
            .SingleAsync(Cancellation));

    private Task<Guid> StoredAuthUserAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .AsNoTracking()
            .Where(person => person.Id == personId)
            .Select(person => person.AuthUserId!.Value)
            .SingleAsync(Cancellation));

    /// <summary>
    /// One query over the person's own navigations, as <c>service_role</c>: the subject is what
    /// the four functions wrote, not what a policy lets a caller see.
    /// </summary>
    private Task<StoredCase> StoredCaseAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .AsNoTracking()
            .Where(person => person.Id == personId)
            .Select(person => new StoredCase(
                person.FirstName,
                person.Email,
                person.Phone,
                person.AuthUserId != null,
                person.Properties.Count,
                person.Properties.SelectMany(property => property.PropertyValues).Count(),
                person.Goals.Count,
                person.Loans.Count,
                person.Loans.Count(loan => loan.MortgageLoan != null),
                person.ConsentEvents.Count,
                person.IsChild,
                person.Household!.People.Count))
            .SingleAsync(Cancellation));

    /// <summary>The adults and children linked to the person's household, the person included.</summary>
    private Task<(int Adults, int Children)> HouseholdSizeAsync(Guid personId) =>
        database.QueryAsServiceRole(async services =>
        {
            var isChildFlags = await services.Context().People
                .AsNoTracking()
                .Where(person => person.Id == personId)
                .SelectMany(person => person.Household!.People)
                .Select(member => member.IsChild)
                .ToListAsync(Cancellation);

            return (isChildFlags.Count(isChild => !isChild), isChildFlags.Count(isChild => isChild));
        });

    /// <summary>The person's household and everyone linked to it, the person included.</summary>
    private Task<(Guid HouseholdId, List<Guid> MemberIds)> HouseholdMembersAsync(Guid personId) =>
        database.QueryAsServiceRole(async services =>
        {
            var householdId = await services.Context().People
                .Where(person => person.Id == personId)
                .Select(person => person.HouseholdId!.Value)
                .SingleAsync(Cancellation);
            var memberIds = await services.Context().People
                .Where(person => person.HouseholdId == householdId)
                .Select(person => person.Id)
                .ToListAsync(Cancellation);

            return (householdId, memberIds);
        });

    /// <summary>How many of the household row and the given people still exist.</summary>
    private Task<int> SurvivingRowsAsync(Guid householdId, List<Guid> personIds) =>
        database.QueryAsServiceRole(async services =>
            await services.Context().Households.CountAsync(household => household.Id == householdId, Cancellation)
            + await services.Context().People.CountAsync(person => personIds.Contains(person.Id), Cancellation));

    private Task<PersonStamps> StampsAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .AsNoTracking()
            .Where(person => person.Id == personId)
            .Select(person => new PersonStamps(person.PhoneConfirmedAt, person.OnboardingCompletedAt))
            .SingleAsync(Cancellation));

    /// <summary>The two moments registration stamps on the person row.</summary>
    private sealed record PersonStamps(DateTime? PhoneConfirmedAt, DateTime? OnboardingCompletedAt);

    /// <summary>What the funnel left in the database for one person.</summary>
    /// <param name="FirstName">Contact PII, written by the last of the four functions.</param>
    /// <param name="Email">The same, and the address the confirmation went to.</param>
    /// <param name="Phone">The number the proof carried.</param>
    /// <param name="AuthUserLinked">Whether the person still points at an auth user.</param>
    /// <param name="Properties">Property links.</param>
    /// <param name="Valuations">Valuations under those properties.</param>
    /// <param name="Goals">Goal rows.</param>
    /// <param name="Loans">Loan links.</param>
    /// <param name="MortgageLoans">Loans carrying mortgage detail.</param>
    /// <param name="ConsentEvents">Consent events.</param>
    /// <param name="IsChild">Whether the signup provisioned the caller as a child rather than an adult.</param>
    /// <param name="HouseholdMembers">
    /// Members of the person's household — folds "the household exists" and "signup provisions
    /// exactly one adult" into this one equality, rather than a household read of its own.
    /// </param>
    private sealed record StoredCase(
        string? FirstName,
        string? Email,
        string? Phone,
        bool AuthUserLinked,
        int Properties,
        int Valuations,
        int Goals,
        int Loans,
        int MortgageLoans,
        int ConsentEvents,
        bool IsChild,
        int HouseholdMembers);
}
