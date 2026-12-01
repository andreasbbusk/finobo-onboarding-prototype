using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.HubSpot;
using FinoboPlatform.Api.Modules.Onboarding.Requests;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Recall;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.Core.Telemetry;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Onboarding;

/// <summary>
/// The three onboarding endpoints at the wire, over scripted stores: the write window is never
/// consulted here, and <c>OnboardingCreateAccountTests</c> proves the flow completes.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class OnboardingEndpointTests
{
    private const string CreateAccountPath = "/onboarding/create-account";

    private const string ConfirmAccountPath = "/onboarding/confirm-account";

    /// <summary>The length the provider mails.</summary>
    private const string Code = "12345678";
    private const string ResultPath = "/onboarding/result";
    private const string EconomicCheckPath = "/onboarding/economic-check";

    private const string SubmittedRepayment = "afdrag";

    private const string PosthogDistinctId = "ph-1";

    private const string EconomicCheckBody =
        """
        {"acceptedEconomicCheck":true,"email":"ny.kunde@finobo.dk",
         "consents":[{"consentType":"marketing_information","granted":true}],
         "result":{"monthlySavings":1200,"yearlySavings":14400,
         "debtReduction":50000,"freeEquity":250000,"newMonthlyPayment":9000}}
        """;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>The registration payload, with the number the proof cookie carries.</summary>
    /// <param name="phone">The contact's number; one that differs from the proof's is refused.</param>
    /// <param name="goals">The goals array, so a test can send an empty one.</param>
    /// <param name="repayment">The loan's repayment profile, so a test can send one the enum excludes.</param>
    private static string RegistrationBody(
        string phone = OnboardingApiHost.ProofPhone,
        string goals = """[{"kind":"renovation"},{"kind":"other","freeText":"Ny carport"}]""",
        string repayment = SubmittedRepayment,
        string email = OnboardingApiHost.ContactEmail) =>
        $$"""
        {
          "property": {
            "address": "Njalsgade 21", "zipCode": 2300, "city": "København S",
            "propertyType": "Ejerlejlighed", "squareMeters": 95,
            "estimatedValue": 3500000, "estimatedValueSignal": "avm", "bbrNumber": "BBR-12345678",
            "enrichmentData": { "provider": "raadtilbolig" }
          },
          "goals": {{goals}},
          "loans": [{
            "id": "00000000-0000-4000-8000-000000000001", "category": "realkredit",
            "remainingDebt": 2500000, "interestRate": 4.5, "remainingTermYears": 25,
            "rateType": "fast", "repayment": "{{repayment}}"
          }],
          "contact": {
            "firstName": "Test", "lastName": "Bruger", "email": "{{email}}",
            "phone": "{{phone}}",
            "consents": [{ "consentType": "customer_service_communication", "granted": true }]
          }
        }
        """;

    /// <summary>The registration payload, with one loan per entry of <paramref name="categories"/>.</summary>
    private static string RegistrationBodyWithLoans(IEnumerable<string> categories)
    {
        var body = JsonNode.Parse(RegistrationBody())!;
        body["loans"] = JsonNode.Parse(RefinancingCalculatorBodies.LoansJson(categories));

        return body.ToJsonString();
    }

    [Fact]
    public async Task Create_account_answers_202_with_the_flow_id_and_no_location()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody()));
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Null(response.Headers.Location);

        // The API sets no finobo_* cookie: apps/web owns them, and setting one would break the
        // web session layer and the CORS model. PhoneGuardTests holds this for the guards.
        Assert.DoesNotContain("Set-Cookie", response.Headers.Select(header => header.Key));
        Assert.Equal($$"""{"flowId":"{{host.Flows.Flow?.Id}}"}""", body);
    }

    [Theory]
    [MemberData(nameof(PlusAddressCases.Accepted), MemberType = typeof(PlusAddressCases))]
    public async Task Create_account_persists_a_case_whose_address_the_policy_accepts(string environment, string address)
    {
        await using var host = await OnboardingApiHost.StartAsync(environmentName: environment);

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody(email: address)));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(address, Assert.Single(host.People.Created).Contact.Email);
    }

    [Theory]
    [MemberData(nameof(PlusAddressCases.Refused), MemberType = typeof(PlusAddressCases))]
    public async Task Create_account_refuses_a_plus_address_before_any_write(string environment, string address)
    {
        await using var host = await OnboardingApiHost.StartAsync(environmentName: environment);

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody(email: address)));

        await PlusAddressCases.AssertRefusedAsync(response, environment);
        Assert.Empty(host.People.Created);
        Assert.Empty(host.OnboardingRepository.Calls);
        Assert.Empty(host.Identity.Steps);
    }

    [Fact]
    public async Task Create_account_runs_the_four_writes_and_leaves_the_window_open()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody()));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        // The completion stamp closes the write window, and these writes rerun if the code never arrives (D127).
        Assert.Equal(
            [
                OnboardingWrite.Property,
                OnboardingWrite.Goals,
                OnboardingWrite.Loans,
                OnboardingWrite.Contact,
            ],
            host.OnboardingRepository.Calls);
    }

    [Fact]
    public async Task Create_account_creates_the_person_row_with_no_login()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody()));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var created = Assert.Single(host.People.Created);
        Assert.Equal(OnboardingApiHost.ContactEmail, created.Contact.Email);
        Assert.Equal(OnboardingApiHost.ProofPhone, created.Contact.Phone);
        Assert.Equal("Test", created.FirstName);
        Assert.Equal("Bruger", created.LastName);
        Assert.Empty(host.People.Provisioned);
        Assert.Empty(host.People.Linked);
    }

    [Fact]
    public async Task Create_account_opens_the_registration_and_reaches_no_directory()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody()));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(
            [ScriptedNativeAuthentication.SignUpStartStep, "signup-challenge"],
            host.Identity.Steps);
        Assert.Empty(host.Accounts.Calls);
    }

    [Fact]
    public async Task Create_account_persists_what_the_caller_sent()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody()));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("Njalsgade 21", host.OnboardingRepository.Property?.Address);
        Assert.Equal(
            [new OnboardingGoal(GoalKind.Renovation, null), new OnboardingGoal(GoalKind.Other, "Ny carport")],
            host.OnboardingRepository.Goals);
        Assert.Equal("realkredit", Assert.Single(host.OnboardingRepository.Loans!).Category);
        Assert.Equal(SubmittedRepayment, Assert.Single(host.OnboardingRepository.Loans!).Repayment);
        Assert.Equal(OnboardingApiHost.ProofPhone, host.OnboardingRepository.Contact?.Phone);
        Assert.Equal("signup_form", host.OnboardingRepository.ConsentSource);
    }

    [Fact]
    public async Task Create_account_captures_nothing_yet()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody()));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(host.Analytics.Captured);
    }

    [Fact]
    public async Task Create_account_skips_the_goal_write_for_an_empty_goal_set()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody(goals: "[]")));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.DoesNotContain(OnboardingWrite.Goals, host.OnboardingRepository.Calls);
    }

    [Fact]
    public async Task Create_account_answers_400_when_a_goal_kind_repeats()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(
                HttpMethod.Post, CreateAccountPath, RegistrationBody(goals: """[{"kind":"move"},{"kind":"move"}]""")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", "Request validation failed"), await ErrorAsync(response));
        Assert.Empty(host.OnboardingRepository.Calls);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(HouseholdFieldRules.MaxHouseholdAdults, HouseholdFieldRules.MaxChildren)]
    public async Task Create_account_provisions_the_household_size_the_caller_sent(int adults, int children)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, WithHousehold(adults, children)));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal((adults, children), host.Households.RequestedSize);
    }

    [Fact]
    public async Task Create_account_provisions_one_adult_and_no_children_when_the_household_is_omitted()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody()));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal((1, 0), host.Households.RequestedSize);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(HouseholdFieldRules.MaxHouseholdAdults + 1, 0)]
    [InlineData(1, -1)]
    [InlineData(1, HouseholdFieldRules.MaxChildren + 1)]
    public async Task Create_account_answers_400_when_a_household_count_is_out_of_range(int adults, int children)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, WithHousehold(adults, children)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", "Request validation failed"), await ErrorAsync(response));
        Assert.Empty(host.OnboardingRepository.Calls);
        Assert.Null(host.Households.RequestedSize);
    }

    [Fact]
    public async Task Create_account_answers_400_when_the_proof_is_for_another_number()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody(phone: "+4533445566")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", OnboardingMessages.PhoneProofMismatch), await ErrorAsync(response));
        Assert.Empty(host.Identity.Steps);
    }

    [Fact]
    public async Task Create_account_answers_400_when_the_contact_has_no_number()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = RegistrationBody().Replace($"\"phone\": \"{OnboardingApiHost.ProofPhone}\",", string.Empty, StringComparison.Ordinal);

        using var response = await SendAsync(host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, body));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", "Request validation failed"), await ErrorAsync(response));
        Assert.Empty(host.Identity.Steps);
    }

    [Fact]
    public async Task Create_account_answers_400_when_the_repayment_profile_is_not_one_of_the_two()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody(repayment: "med afdrag")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", "Request validation failed"), await ErrorAsync(response));
        Assert.Empty(host.Identity.Steps);
        Assert.Empty(host.OnboardingRepository.Calls);
    }

    [Theory]
    [MemberData(nameof(LoanLimitCases.CategoryListsAndAcceptance), MemberType = typeof(LoanLimitCases))]
    public async Task Create_account_takes_each_loan_category_up_to_its_limit(string[] categories, bool accepted)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBodyWithLoans(categories)));

        Assert.Equal(accepted ? HttpStatusCode.Accepted : HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_account_reports_a_loan_count_over_a_category_limit_under_loans()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(
                HttpMethod.Post, CreateAccountPath, RegistrationBodyWithLoans(Enumerable.Repeat(LoanCategories.CarLoan, 3))));
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var error = payload.RootElement.GetProperty("error");

        Assert.Equal("bad_request", error.GetProperty("code").GetString());
        Assert.Equal(
            "loans takes at most 2 car loans",
            Assert.Single(error.GetProperty("details").GetProperty(nameof(CreateAccountRequest.Loans)).EnumerateArray()).GetString());
    }

    [Theory]
    [InlineData("avm", null, HttpStatusCode.Accepted)]
    [InlineData("public_valuation", "raadtilbolig", HttpStatusCode.Accepted)]
    [InlineData(null, "user_input", HttpStatusCode.Accepted)]
    [InlineData(null, null, HttpStatusCode.BadRequest)]
    [InlineData(null, "raadtilbolig", HttpStatusCode.BadRequest)]
    [InlineData("vur", null, HttpStatusCode.BadRequest)]
    [InlineData("vur", "user_input", HttpStatusCode.BadRequest)]
    public async Task Create_account_takes_an_estimate_only_with_its_signal_or_as_a_correction(
        string? signal,
        string? source,
        HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, WithAttribution(signal, source)));

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(expected == HttpStatusCode.Accepted, host.OnboardingRepository.Calls.Count > 0);
    }

    [Fact]
    public async Task Create_account_takes_no_attribution_for_a_property_with_no_estimate()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(WithAttribution(signal: null, source: null))!.AsObject();
        body["property"]!["estimatedValue"] = null;

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, body.ToJsonString()));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    // The zip code's [Range] sits on the base class, which the validation generator registers apart.
    [Fact]
    public async Task Create_account_answers_400_when_the_zip_code_is_out_of_range()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, WithPropertyField("zipCode", 999)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", "Request validation failed"), await ErrorAsync(response));
        Assert.Empty(host.OnboardingRepository.Calls);
    }

    [Fact]
    public async Task Create_account_answers_400_when_the_value_source_is_not_one_of_the_two()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, WithPropertyField("estimatedValueSource", "bbr")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", "Request validation failed"), await ErrorAsync(response));
        Assert.Empty(host.OnboardingRepository.Calls);
    }

    [Theory]
    [InlineData(PropertyValueSources.Raadtilbolig)]
    [InlineData(PropertyValueSources.UserInput)]
    public async Task Create_account_persists_a_value_source_the_contract_publishes(string source)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, WithPropertyField("estimatedValueSource", source)));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(source, host.OnboardingRepository.Property?.EstimatedValueSource);
    }

    [Fact]
    public async Task Create_account_publishes_every_contact_field_it_enforces()
    {
        var contact = PublishedContactComponent();
        await using var host = await OnboardingApiHost.StartAsync();

        Assert.Equal(HttpStatusCode.Accepted, await StatusOfAsync(host, WithoutContactField(null)));

        var refused = new List<string>();
        foreach (var field in contact["properties"]!.AsObject().Select(property => property.Key))
        {
            if (await StatusOfAsync(host, WithoutContactField(field)) == HttpStatusCode.BadRequest)
            {
                refused.Add(field);
            }
        }

        Assert.Equal(Sorted(contact["required"]!.AsArray().Select(name => name!.GetValue<string>())), Sorted(refused));
    }

    [Fact]
    public async Task Create_account_answers_409_when_the_address_already_has_an_account()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Identity.FailsAt = ScriptedNativeAuthentication.SignUpStartStep;
        host.Identity.FailureCode = IdentityErrorCodes.UserAlreadyExists;

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody()));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(("conflict", AuthModuleMessages.AccountAlreadyExists), await ErrorAsync(response));
        Assert.Empty(host.Accounts.Calls);
    }

    [Fact]
    public async Task Create_account_keeps_the_case_and_reaches_no_provider_when_a_write_fails()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.OnboardingRepository.FailsAt = OnboardingWrite.Loans;

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody()));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(("internal_error", OnboardingMessages.CaseWriteFailed), await ErrorAsync(response));

        // Nothing exists outside Postgres yet, and the person row is kept (D143).
        Assert.Empty(host.Identity.Steps);
        Assert.Single(host.People.Created);
        Assert.Empty(host.People.Unlinked);
    }

    [Fact]
    public async Task Create_account_leaves_the_window_open_when_a_write_fails()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.OnboardingRepository.FailsAt = OnboardingWrite.Property;

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody()));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain(OnboardingWrite.Completion, host.OnboardingRepository.Calls);
        Assert.Empty(host.Analytics.Captured);
    }

    [Fact]
    public async Task Create_account_answers_404_when_the_person_row_is_gone()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.OnboardingRepository.ContactWritten = false;

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(
            ("not_found", OnboardingMessages.PersonNotFoundAfterRegistration),
            await ErrorAsync(response));
        Assert.Empty(host.Identity.Steps);
    }

    [Fact]
    public async Task Confirm_account_answers_201_with_the_account_and_its_session()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var flowId = await OpenedAsync(host);

        using var response = await SendAsync(host, Confirming(flowId));
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(
            OnboardingApiHost.AuthUserId.ToString(),
            payload.RootElement.GetProperty("user").GetProperty("id").GetString());
        Assert.Equal(
            host.Identity.IssuedAccessToken,
            payload.RootElement.GetProperty("session").GetProperty("accessToken").GetString());
    }

    [Fact]
    public async Task Confirm_account_stamps_the_completion_as_its_last_write()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var flowId = await OpenedAsync(host);

        using var response = await SendAsync(host, Confirming(flowId));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(OnboardingWrite.Completion, host.OnboardingRepository.Calls[^1]);
    }

    [Fact]
    public async Task Confirm_account_links_the_new_account_to_the_case()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var flowId = await OpenedAsync(host);

        using var response = await SendAsync(host, Confirming(flowId));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(
            [(OnboardingApiHost.PersonId, OnboardingApiHost.AuthUserId)],
            host.People.Linked);
    }

    [Fact]
    public async Task Confirm_account_captures_the_funnel_event_against_the_new_account()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var flowId = await OpenedAsync(host);

        using var response = await SendAsync(host, Confirming(flowId));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains(
            host.Analytics.Captured,
            captured => captured.Name == AnalyticsEvent.OnboardingAccountCreated
                && captured.DistinctId == OnboardingApiHost.AuthUserId.ToString());
    }

    [Fact]
    public async Task Confirm_account_deletes_the_account_and_keeps_the_case_when_the_stamp_fails()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var flowId = await OpenedAsync(host);
        host.OnboardingRepository.FailsAt = OnboardingWrite.Completion;
        host.OnboardingRepository.Failure = new InternalErrorException(OnboardingMessages.RegistrationCompletionFailed);

        using var response = await SendAsync(host, Confirming(flowId));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(
            ("internal_error", OnboardingMessages.RegistrationCompletionFailed),
            await ErrorAsync(response));
        Assert.Contains("DeleteAccountAsync", host.Accounts.Calls);
        Assert.Single(host.People.Created);
    }

    [Fact]
    public async Task Confirm_account_detaches_the_person_before_deleting_the_account_it_rolls_back()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var flowId = await OpenedAsync(host);
        host.OnboardingRepository.RegistrationCompleted = false;

        using var response = await SendAsync(host, Confirming(flowId));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal([OnboardingApiHost.AuthUserId], host.People.Unlinked);
        Assert.Contains("DeleteAccountAsync", host.Accounts.Calls);
    }

    [Fact]
    public async Task Confirm_account_reports_a_rollback_it_could_not_perform()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var flowId = await OpenedAsync(host);
        host.OnboardingRepository.RegistrationCompleted = false;
        host.Accounts.FailingCall = "DeleteAccountAsync";
        host.Accounts.Failure = new IdentityFailure(500, "unexpected_failure");

        using var response = await SendAsync(host, Confirming(flowId));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var reported = Assert.Single(host.Issues.Captured);
        Assert.Equal(IssueLevel.Error, reported.Level);
        Assert.Equal(AuthModuleMessages.RollbackFailed, reported.Message);
        Assert.Equal(OnboardingApiHost.AuthUserId, reported.Context?["accountId"]);
    }

    [Fact]
    public async Task Confirm_account_still_deletes_the_account_when_the_person_cannot_be_detached()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var flowId = await OpenedAsync(host);
        host.OnboardingRepository.RegistrationCompleted = false;
        host.People.UnlinkFailure = new InternalErrorException(PersonIdentityMessages.ProvisioningFailed);

        using var response = await SendAsync(host, Confirming(flowId));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("DeleteAccountAsync", host.Accounts.Calls);
        Assert.Contains(host.Issues.Captured, issue => issue.Message == AuthModuleMessages.DetachFailed);
    }

    // This confirm stamps `phone_confirmed_at`, and a plain sign-up's person has no phone.
    [Fact]
    public async Task Confirm_account_refuses_a_plain_sign_ups_flow_the_way_it_refuses_an_unknown_one()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var flowId = await OpenedAsync(host);
        host.Flows.Flow = host.Flows.Flow! with { Kind = SignUpFlowKind.SignUp };

        using var plainFlow = await SendAsync(host, Confirming(flowId));
        using var unknownFlow = await SendAsync(host, Confirming(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.BadRequest, plainFlow.StatusCode);
        Assert.Equal(await ErrorAsync(unknownFlow), await ErrorAsync(plainFlow));
        Assert.DoesNotContain(OnboardingWrite.Completion, host.OnboardingRepository.Calls);
    }

    [Fact]
    public async Task Confirm_account_answers_403_without_a_proof()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Anonymous(HttpMethod.Post, ConfirmAccountPath, Confirmation(Guid.NewGuid())));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(("forbidden", AuthMessages.PhoneVerificationRequired), await ErrorAsync(response));
        Assert.Empty(host.Identity.Steps);
    }

    [Fact]
    public async Task Create_account_answers_403_without_a_proof()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Anonymous(HttpMethod.Post, CreateAccountPath, RegistrationBody()));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(("forbidden", AuthMessages.PhoneVerificationRequired), await ErrorAsync(response));
        Assert.Empty(host.Identity.Steps);
        Assert.Empty(host.OnboardingRepository.Calls);
    }

    // The request carries a live proof; ASP.NET Core refuses any endpoint whose authorization
    // metadata no middleware evaluated.
    [Theory]
    [InlineData("POST", CreateAccountPath)]
    [InlineData("POST", ConfirmAccountPath)]
    [InlineData("POST", EconomicCheckPath)]
    [InlineData("GET", ResultPath)]
    public async Task No_endpoint_is_served_without_the_authorization_middleware(string method, string path)
    {
        await using var host = await OnboardingApiHost.StartAsync(
            OnboardingApiHost.LiveProof(),
            guarded: false);

        var body = method switch
        {
            "GET" => null,
            _ when path == CreateAccountPath => RegistrationBody(),
            _ when path == ConfirmAccountPath => Confirmation(Guid.NewGuid()),
            _ => EconomicCheckBody,
        };

        using var response = await SendAsync(host, OnboardingApiHost.Proved(new HttpMethod(method), path, body));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Empty(host.Identity.Steps);
        Assert.Empty(host.OnboardingRepository.Calls);
    }

    [Fact]
    public async Task Get_result_answers_the_figures_of_the_newest_run()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, OnboardingApiHost.Authenticated(HttpMethod.Get, ResultPath));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            """
            {"result":{"monthlySavings":6723,"yearlySavings":81000,"debtReduction":0,"freeEquity":1550000,"currentMonthlyPayment":14890,"newMonthlyPayment":8167,"loanToValue":0.6125},"goals":["renovation","other"]}
            """,
            await response.Content.ReadAsStringAsync(Cancellation));
    }

    [Fact]
    public async Task Get_result_answers_null_and_the_goal_kinds_when_the_caller_has_no_runs()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.OnboardingRecallRepository.Recall = new OnboardingRecall(Figures: null, Goals: [GoalKind.Move]);

        using var response = await SendAsync(host, OnboardingApiHost.Authenticated(HttpMethod.Get, ResultPath));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("""{"result":null,"goals":["move"]}""", await response.Content.ReadAsStringAsync(Cancellation));
    }

    [Fact]
    public async Task Get_result_answers_404_when_the_caller_has_no_person_row()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.OnboardingRecallRepository.Recall = null;

        using var response = await SendAsync(host, OnboardingApiHost.Authenticated(HttpMethod.Get, ResultPath));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(("not_found", AuthMessages.PersonNotFound), await ErrorAsync(response));
    }

    [Fact]
    public async Task Get_result_answers_500_without_repeating_what_the_database_said()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.OnboardingRecallRepository.Failure = new Core.Errors.InternalErrorException(
            OnboardingMessages.RecallFailed,
            new InvalidOperationException("Failing row contains (secret-financial-figures)"));

        using var response = await SendAsync(host, OnboardingApiHost.Authenticated(HttpMethod.Get, ResultPath));
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(("internal_error", OnboardingMessages.RecallFailed), await ErrorAsync(response));
        Assert.DoesNotContain("secret-financial-figures", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_result_answers_401_without_a_session()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, OnboardingApiHost.Anonymous(HttpMethod.Get, ResultPath));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(host.OnboardingRecallRepository.LastAuthUserId);
    }

    [Fact]
    public async Task Get_result_reads_for_the_caller_behind_the_token()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, OnboardingApiHost.Authenticated(HttpMethod.Get, ResultPath));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(OnboardingApiHost.AuthUserId, host.OnboardingRecallRepository.LastAuthUserId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Economic_check_answers_204_and_captures_either_answer_against_the_posthog_id(bool accepted)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            WithPosthogIds(OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, EconomicCheckAnswer(accepted))));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync(Cancellation));
        var leadEvent = Assert.Single(host.Analytics.Captured, capture => capture.Name == AnalyticsEvent.OnboardingLeadSubmittedFull);
        Assert.Equal(PosthogDistinctId, leadEvent.DistinctId);
        Assert.Equal(accepted, leadEvent.Properties?["accepted_economic_check"]);
        Assert.Equal("session-1", leadEvent.Properties?["$session_id"]);
    }

    [Fact]
    public async Task Economic_check_without_a_result_captures_the_answer_and_queues_nothing()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(EconomicCheckBody)!.AsObject();
        body.Remove("result");

        using var response = await SendAsync(
            host,
            WithPosthogIds(OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, body.ToJsonString())));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(
            [AnalyticsEvent.OnboardingLeadSubmittedFull, AnalyticsEvent.CalculatorEconomicCheckAccepted],
            host.Analytics.Captured.Select(capture => capture.Name));
        Assert.Empty(host.HubSpotUpload.EconomicChecks);
    }

    [Fact]
    public async Task Economic_check_answers_204_when_the_handoff_throws()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Analytics.Failure = new InvalidOperationException("analytics is down");

        using var response = await SendAsync(
            host,
            WithPosthogIds(OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, EconomicCheckBody)));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Economic_check_answers_204_without_a_posthog_id_and_captures_nothing()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, EconomicCheckBody));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(host.Analytics.Captured);
    }

    [Theory]
    [InlineData(100, HttpStatusCode.NoContent)]
    [InlineData(101, HttpStatusCode.BadRequest)]
    public async Task Economic_check_takes_an_email_of_at_most_100_characters(int length, HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var email = new string('a', length - "@finobo.dk".Length) + "@finobo.dk";

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(
                HttpMethod.Post,
                EconomicCheckPath,
                EconomicCheckBody.Replace("ny.kunde@finobo.dk", email, StringComparison.Ordinal)));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Economic_check_answers_400_without_an_email()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(
                HttpMethod.Post,
                EconomicCheckPath,
                EconomicCheckBody.Replace("\"email\":\"ny.kunde@finobo.dk\",", string.Empty, StringComparison.Ordinal)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Analytics.Captured);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Economic_check_queues_the_requests_email_and_answer_under_marketing_consent(bool accepted)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, EconomicCheckWith("acceptedEconomicCheck", accepted)));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(("ny.kunde@finobo.dk", accepted), Assert.Single(host.HubSpotUpload.EconomicChecks));
    }

    [Theory]
    [InlineData("""[{"consentType":"marketing_information","granted":false}]""")]
    [InlineData("""[{"consentType":"one_to_one","granted":true}]""")]
    public async Task Economic_check_without_marketing_consent_queues_nothing_and_logs_one_line_without_identifiers(
        string consents)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, EconomicCheckWith("consents", JsonNode.Parse(consents))));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(host.HubSpotUpload.EconomicChecks);
        var line = Assert.Single(host.Logs.Records, log => log.Category == typeof(MarketingConsentGate).FullName);
        Assert.Equal(LogLevel.Information, line.Level);
        Assert.DoesNotContain("ny.kunde@finobo.dk", line.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["{OriginalFormat}"], line.Fields.Keys);
    }

    [Fact]
    public async Task Economic_check_answers_400_without_consents()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(EconomicCheckBody)!.AsObject();
        body.Remove("consents");

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, body.ToJsonString()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.HubSpotUpload.EconomicChecks);
    }

    [Theory]
    [InlineData(CreateAccountPath, null, "goals")]
    [InlineData(CreateAccountPath, null, "loans")]
    [InlineData(CreateAccountPath, "contact", "consents")]
    [InlineData(EconomicCheckPath, null, "consents")]
    public async Task A_null_list_item_is_a_bad_request(string path, string? parent, string list)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(path == CreateAccountPath ? RegistrationBody() : EconomicCheckBody)!;
        (parent is null ? body : body[parent]!)[list] = JsonNode.Parse("[null]");

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, path, body.ToJsonString()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", BadRequestException.RequestValidationFailed), await ErrorAsync(response));
    }

    [Fact]
    public async Task Economic_check_answers_403_without_a_proof()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Anonymous(HttpMethod.Post, EconomicCheckPath, EconomicCheckBody));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(host.Analytics.Captured);
    }

    /// <summary>Adds the browser's PostHog ids, as the web tier forwards them for a caller with statistics consent.</summary>
    private static HttpRequestMessage WithPosthogIds(HttpRequestMessage request)
    {
        request.Headers.Add(PlatformHeaders.PosthogDistinctId, PosthogDistinctId);
        request.Headers.Add(PlatformHeaders.PosthogSessionId, "session-1");
        return request;
    }

    /// <summary><see cref="EconomicCheckBody"/> with its top-level <paramref name="field"/> replaced.</summary>
    private static string EconomicCheckWith(string field, JsonNode? value)
    {
        var body = JsonNode.Parse(EconomicCheckBody)!;
        body[field] = value;

        return body.ToJsonString();
    }

    private static string EconomicCheckAnswer(bool accepted) =>
        EconomicCheckBody.Replace(
            "\"acceptedEconomicCheck\":true",
            accepted ? "\"acceptedEconomicCheck\":true" : "\"acceptedEconomicCheck\":false",
            StringComparison.Ordinal);

    /// <summary>The confirm-account body for <paramref name="flowId"/> and the scripted code.</summary>
    private static string Confirmation(Guid flowId) => $$"""{"flowId":"{{flowId}}","code":"{{Code}}"}""";

    private static HttpRequestMessage Confirming(Guid flowId) =>
        OnboardingApiHost.Proved(HttpMethod.Post, ConfirmAccountPath, Confirmation(flowId));

    /// <summary>A registration already open over a persisted case.</summary>
    private static async Task<Guid> OpenedAsync(OnboardingApiHost host)
    {
        using var request = OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, RegistrationBody());
        using var response = await host.Client.SendAsync(request, Cancellation);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        return host.Flows.Flow!.Id;
    }

    /// <summary>
    /// Sends the request and disposes it only afterwards: disposed earlier, its content goes with it
    /// and a request with a body arrives without one.
    /// </summary>
    private static async Task<HttpResponseMessage> SendAsync(OnboardingApiHost host, HttpRequestMessage request)
    {
        using (request)
        {
            return await host.Client.SendAsync(request, Cancellation);
        }
    }

    /// <summary>The status of one create-account attempt, and nothing else about it.</summary>
    private static async Task<HttpStatusCode> StatusOfAsync(OnboardingApiHost host, string body)
    {
        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, body));

        return response.StatusCode;
    }

    /// <summary>
    /// <see cref="RegistrationBody"/> with one key removed from its contact block, or
    /// unchanged when <paramref name="field"/> is null, which is the control.
    /// </summary>
    private static string WithoutContactField(string? field)
    {
        var body = JsonNode.Parse(RegistrationBody())!.AsObject();
        if (field is not null)
        {
            Assert.True(body["contact"]!.AsObject().Remove(field), $"contact has no '{field}' to remove");
        }

        return body.ToJsonString();
    }

    /// <summary><see cref="RegistrationBody"/> with a household of the given size.</summary>
    private static string WithHousehold(int adults, int children)
    {
        var body = JsonNode.Parse(RegistrationBody())!.AsObject();
        body["household"] = new JsonObject { ["adults"] = adults, ["children"] = children };

        return body.ToJsonString();
    }

    /// <summary><see cref="RegistrationBody"/> with one field of the property replaced.</summary>
    private static string WithPropertyField(string field, JsonNode value)
    {
        var body = JsonNode.Parse(RegistrationBody())!.AsObject();
        body["property"]![field] = value;

        return body.ToJsonString();
    }

    /// <summary>
    /// The component <c>CreateAccountRequest.contact</c> points at, read from the committed document,
    /// which is the subject, rather than off the C# type.
    /// </summary>
    private static JsonObject PublishedContactComponent()
    {
        var schemas = JsonNode.Parse(RepositorySources.Read(RepositorySources.OpenApiDocument))!
            .AsObject()["components"]!["schemas"]!.AsObject();
        var reference = schemas["CreateAccountRequest"]!["properties"]!["contact"]!["$ref"]!.GetValue<string>();

        return schemas[reference[(reference.LastIndexOf('/') + 1)..]]!.AsObject();
    }

    private static IReadOnlyList<string> Sorted(IEnumerable<string> names) =>
        [.. names.Order(StringComparer.Ordinal)];

    private static async Task<(string Code, string Message)> ErrorAsync(HttpResponseMessage response)
    {
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var error = payload.RootElement.GetProperty("error");

        return (error.GetProperty("code").GetString() ?? string.Empty,
                error.GetProperty("message").GetString() ?? string.Empty);
    }

    /// <summary>The registration body with the estimate's signal and source set, or absent where null.</summary>
    private static string WithAttribution(string? signal, string? source)
    {
        var body = JsonNode.Parse(RegistrationBody())!.AsObject();
        var property = body["property"]!.AsObject();
        property.Remove("estimatedValueSignal");

        if (signal is not null)
        {
            property["estimatedValueSignal"] = signal;
        }

        if (source is not null)
        {
            property["estimatedValueSource"] = source;
        }

        return body.ToJsonString();
    }
}
