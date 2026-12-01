using System.Net;
using System.Text.Json.Nodes;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Calculators;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Onboarding;

/// <summary>
/// The calculator run <c>POST /onboarding/create-account</c> makes after persisting, then discards.
/// Nothing in the response shows it, yet without it <c>GET /onboarding/result</c> answers null, so
/// every assertion is about a seam.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class OnboardingCalculatorCallSiteTests
{
    private const string CreateAccountPath = "/onboarding/create-account";

    /// <summary>The id the registration body's one loan carries, which the contract allows.</summary>
    private static readonly Guid SentLoanId = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_registration_with_loans_runs_one_calculation_for_that_person()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, RegistrationBody());

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var run = Assert.Single(host.Calculator.Runs);
        Assert.Equal(OnboardingApiHost.PersonId, run.PersonId);
        Assert.Null(run.AuthUserId);
        Assert.Equal(new CalculatorProperty(new CalculatorValuation(3_500_000, ValueSource.LastSale), 2300), run.Property);
    }

    [Fact]
    public async Task The_run_names_the_same_loan_ids_the_write_was_given()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, RegistrationBody());

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        // Against the body's own id and not only against each other: two halves agreeing on a
        // server-generated id would satisfy the pair while discarding what the client sent.
        Assert.Equal([SentLoanId], [.. host.OnboardingRepository.Loans!.Select(loan => loan.Id)]);
        Assert.Equal(
            [.. host.OnboardingRepository.Loans!.Select(loan => loan.Id)],
            [.. Assert.Single(host.Calculator.Runs).Loans!.Select(loan => loan.Id)]);
        Assert.Equal([2_500_000], [.. Assert.Single(host.Calculator.Runs).Loans!.Select(loan => loan.RemainingDebt)]);
    }

    [Fact]
    public async Task A_loan_sent_without_an_id_is_given_one_that_both_the_write_and_the_run_see()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, WithoutLoanId());

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var written = Assert.Single(host.OnboardingRepository.Loans!).Id;
        Assert.NotEqual(Guid.Empty, written);
        Assert.Equal(written, Assert.Single(Assert.Single(host.Calculator.Runs).Loans!).Id);
    }

    // No loan's debt stands in for the value: with none, the calculator skips the case and stores no run.
    [Fact]
    public async Task A_property_with_no_valuation_reaches_the_calculator_with_none()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, WithoutValuation());

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(
            new CalculatorProperty(Valuation: null, 2300),
            Assert.Single(host.Calculator.Runs).Property);
    }

    [Fact]
    public async Task A_registration_whose_persistence_failed_never_reaches_the_calculator()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.OnboardingRepository.FailsAt = OnboardingWrite.Contact;

        using var response = await SendAsync(host, RegistrationBody());

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Empty(host.Calculator.Runs);
    }

    [Fact]
    public async Task A_run_that_could_not_be_stored_still_leaves_the_registration_at_202()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Calculator.Persisted = false;

        using var response = await SendAsync(host, RegistrationBody());

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Single(host.Calculator.Runs);
    }

    [Fact]
    public async Task A_calculator_failure_leaves_the_registration_unopened()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Calculator.Failure = new InternalErrorException("The calculator run failed");

        using var response = await SendAsync(host, RegistrationBody());

        // The calculator runs before the tenant is reached, and the person row is kept (D143).
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Empty(host.Identity.Steps);
        Assert.Single(host.People.Created);
    }

    private static async Task<HttpResponseMessage> SendAsync(OnboardingApiHost host, string body)
    {
        using var request = OnboardingApiHost.Proved(HttpMethod.Post, CreateAccountPath, body);

        return await host.Client.SendAsync(request, Cancellation);
    }

    /// <summary>The registration body, whose one loan owes 2 500 000.</summary>
    private static string RegistrationBody() =>
        $$"""
        {
          "property": {
            "address": "Njalsgade 21", "zipCode": 2300, "city": "København S",
            "propertyType": "Ejerlejlighed", "squareMeters": 95,
            "estimatedValue": 3500000, "estimatedValueSignal": "last_sale", "bbrNumber": "BBR-12345678"
          },
          "goals": [{ "kind": "renovation" }],
          "loans": [{
            "id": "{{SentLoanId}}", "category": "realkredit",
            "remainingDebt": 2500000, "interestRate": 4.5, "remainingTermYears": 25,
            "rateType": "fast", "repayment": "afdrag"
          }],
          "contact": {
            "firstName": "Test", "lastName": "Bruger", "email": "{{OnboardingApiHost.ContactEmail}}",
            "phone": "{{OnboardingApiHost.ProofPhone}}",
            "consents": [{ "consentType": "customer_service_communication", "granted": true }]
          }
        }
        """;

    /// <summary>
    /// <see cref="RegistrationBody"/> with the valuation nulled — the contract declares
    /// it nullable, so this is a body the endpoint accepts rather than a malformed one.
    /// </summary>
    private static string WithoutValuation()
    {
        var body = JsonNode.Parse(RegistrationBody())!.AsObject();
        body["property"]!["estimatedValue"] = null;

        return body.ToJsonString();
    }

    /// <summary><see cref="RegistrationBody"/> with the loan id absent, which the contract allows.</summary>
    private static string WithoutLoanId()
    {
        var body = JsonNode.Parse(RegistrationBody())!.AsObject();
        body["loans"]![0]!.AsObject().Remove("id");

        return body.ToJsonString();
    }
}
