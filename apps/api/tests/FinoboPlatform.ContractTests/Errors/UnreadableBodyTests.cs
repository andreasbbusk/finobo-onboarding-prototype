using System.Net;
using System.Text.Json.Nodes;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Errors;
using Xunit;
using static FinoboPlatform.Api.Errors.PlatformExceptionHandler;

namespace FinoboPlatform.ContractTests.Errors;

/// <summary>
/// A body System.Text.Json refuses before validation runs: the 400 names the failing location by its
/// JSON path, and carries nothing else the caller sent.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class UnreadableBodyTests
{
    private const string SendOtpPath = "/otp/send";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("remainingDebt", null, MissingPropertyMessage, "a missing required property")]
    [InlineData("interestRate", "\"4.5\"", UnreadableValueMessage, "a wrong JSON type")]
    [InlineData("note", "null", UnreadableValueMessage, "an explicit null the contract refuses")]
    [InlineData("refinancingDate", "\"2027-01-01T00:00:00Z\"", UnreadableValueMessage, "a timestamp for a calendar date")]
    public async Task A_loan_property_the_binder_refuses_is_named_by_its_json_path(
        string property,
        string? value,
        string message,
        string _)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(RefinancingCalculatorBodies.Valid)!;
        var loan = body["loans"]![0]!.AsObject();
        if (value is null)
        {
            loan.Remove(property);
        }
        else
        {
            loan[property] = JsonNode.Parse(value);
        }

        var envelope = await SendAsync(
            host.Client,
            OnboardingApiHost.Proved(HttpMethod.Post, OnboardingApiHost.CalculatePath, body.ToJsonString()));

        Assert.Equal($$"""{"$.loans[0].{{property}}":["{{message}}"]}""", envelope.Details.ToString());
    }

    [Fact]
    public async Task Every_missing_property_the_serializer_lists_is_named()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(RefinancingCalculatorBodies.Valid)!;
        var loan = body["loans"]![0]!.AsObject();
        loan.Remove("interestRate");
        loan.Remove("remainingDebt");

        var envelope = await SendAsync(
            host.Client,
            OnboardingApiHost.Proved(HttpMethod.Post, OnboardingApiHost.CalculatePath, body.ToJsonString()));

        Assert.Equal(
            $$"""{"$.loans[0].remainingDebt":["{{MissingPropertyMessage}}"],"$.loans[0].interestRate":["{{MissingPropertyMessage}}"]}""",
            envelope.Details.ToString());
    }

    [Fact]
    public async Task An_unknown_key_on_a_strict_body_is_named_by_its_json_path()
    {
        await using var host = await OtpApiHost.StartAsync();

        var envelope = await SendAsync(
            host.Client,
            OtpApiHost.Post(SendOtpPath, $$"""{"phone":"{{OtpApiHost.Phone}}","bogus":1}"""));

        Assert.Equal($$"""{"$.bogus":["{{UnreadableValueMessage}}"]}""", envelope.Details.ToString());
    }

    [Fact]
    public async Task A_body_that_is_not_json_is_reported_at_the_root()
    {
        await using var host = await OtpApiHost.StartAsync();

        var envelope = await SendAsync(host.Client, OtpApiHost.Post(SendOtpPath, "{ not json"));

        Assert.Equal($$"""{"$":["{{UnreadableValueMessage}}"]}""", envelope.Details.ToString());
    }

    // The first key reaches the path in brackets; the rest are written in dot form.
    [Theory]
    [InlineData("kunde@finobo.dk")]
    [InlineData("kunde@finobo")]
    [InlineData("Søren")]
    [InlineData("jens-hansen-0101901234")]
    public async Task The_answer_carries_no_request_text_and_no_clr_type_name(string key)
    {
        await using var host = await OtpApiHost.StartAsync();
        using var request = OtpApiHost.Post(SendOtpPath, $$"""{"phone":"{{OtpApiHost.Phone}}","{{key}}":1}""");

        using var response = await host.Client.SendAsync(request, Cancellation);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        // The serializer's own message names both the key and the request type.
        Assert.Equal(
            """{"error":{"code":"bad_request","message":"Request validation failed","details":{"$":["Invalid"]}}}""",
            body);
    }

    private static async Task<ErrorEnvelopeView> SendAsync(HttpClient client, HttpRequestMessage request)
    {
        using (request)
        {
            using var response = await client.SendAsync(request, Cancellation);
            var envelope = await ErrorEnvelopeView.ReadAsync(response);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(("bad_request", BadRequestException.RequestValidationFailed), (envelope.Code, envelope.Message));

            return envelope;
        }
    }
}
