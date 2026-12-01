using System.Net;
using System.Text;
using System.Text.Json;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Modules.Person.Requests;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Errors;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Person;

/// <summary>
/// The person module's request half of rule 6. The traps: an absent required field is rejected,
/// the at-least-one-key refine OpenAPI cannot express still applies, and a patch tells an absent
/// field from a null one.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class PersonRequestValidationTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_empty_patch_is_rejected_by_the_at_least_one_key_rule()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PatchAsync(host, "{}");
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", envelope.Code);
        Assert.Equal(BadRequestException.RequestValidationFailed, envelope.Message);
        Assert.Contains(
            UpdatePersonRequest.EmptyPatchMessage,
            envelope.Details.ToString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_patch_carrying_one_field_is_accepted()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PatchAsync(host, """{"city":"Aarhus"}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("""{"zip_code":1000}""")]
    [InlineData("""{"zip_code":1050}""")]
    [InlineData("""{"zip_code":9990}""")]
    [InlineData("""{"zip_code":9999}""")]
    public async Task A_patch_with_a_postcode_inside_the_bounds_is_accepted(string body)
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PatchAsync(host, body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("""{"first_name":""}""", "a name below min(1)")]
    [InlineData("""{"zip_code":999}""", "a postcode below the plausibility bound")]
    [InlineData("""{"zip_code":10000}""", "a postcode above it")]
    public async Task A_patch_that_breaks_a_published_constraint_is_rejected(string body, string _)
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PatchAsync(host, body);
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", envelope.Code);
        Assert.NotNull(envelope.Details);
    }

    [Fact]
    public async Task A_patch_tells_an_absent_field_from_an_explicit_null()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PatchAsync(host, """{"address":null}""");
        var patch = host.Repository.LastPatch;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(patch);
        Assert.True(patch.Address.Provided);
        Assert.Null(patch.Address.Value);
        Assert.False(patch.City.Provided);
        Assert.False(patch.ZipCode.Provided);
    }

    [Fact]
    public async Task A_name_is_trimmed_before_it_is_stored()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PatchAsync(host, """{"first_name":"  Åse  ","city":"  Aarhus  "}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Åse", host.Repository.LastPatch?.FirstName.Value);
        Assert.Equal("Aarhus", host.Repository.LastPatch?.City.Value);
    }

    [Fact]
    public async Task A_name_of_nothing_but_spaces_is_rejected_by_the_trimmed_minimum()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PatchAsync(host, """{"first_name":"   "}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_consent_body_with_no_decision_is_rejected_rather_than_defaulted()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PutConsentAsync(host, "marketing_information", "{}");
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", envelope.Code);

        // The message too: System.Text.Json rejects this body before validation runs, and without the
        // translator the framework's own "Failed to read parameter…" text would reach the wire.
        Assert.Equal(BadRequestException.RequestValidationFailed, envelope.Message);
        Assert.Null(host.Repository.LastAppend);
    }

    [Theory]
    [InlineData("PATCH", "/person", """{"zip_code":"2300"}""", "$.zip_code", "a postcode as a JSON string")]
    [InlineData("PATCH", "/person", """{"zip_code":2300.5}""", "$.zip_code", "a fractional postcode")]
    [InlineData("PATCH", "/person", """{"first_name":null}""", "$.first_name", "an explicit null where the contract is not nullable")]
    [InlineData("PATCH", "/person", """{"last_name":null}""", "$.last_name", "the same on the other name")]
    [InlineData("PUT", "/person/consents/marketing_information", """{"granted":"yes"}""", "$.granted", "a decision as a string")]
    public async Task A_body_that_fails_at_deserialization_carries_the_contracts_rejection(
        string method,
        string path,
        string body,
        string location,
        string _)
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await SendAsync(host, HttpMethod.Parse(method), path, body);
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", envelope.Code);
        Assert.Equal(BadRequestException.RequestValidationFailed, envelope.Message);
        Assert.Equal($$"""{"{{location}}":["{{PlatformExceptionHandler.UnreadableValueMessage}}"]}""", envelope.Details.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_consent_body_carrying_a_decision_is_accepted(bool granted)
    {
        await using var host = await PersonApiHost.StartAsync();
        var body = JsonSerializer.Serialize(new { granted });

        using var response = await PutConsentAsync(host, "marketing_information", body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(granted, host.Repository.LastAppend?.Granted);
    }

    [Theory]
    [InlineData("MarketingInformation")]
    [InlineData("marketing")]
    [InlineData("0")]
    public async Task A_consent_type_outside_the_contract_is_rejected(string type)
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PutConsentAsync(host, type, """{"granted":true}""");
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", envelope.Code);
        Assert.Equal(BadRequestException.RequestValidationFailed, envelope.Message);
        Assert.Null(host.Repository.LastAppend);
    }

    [Theory]
    [InlineData("marketing_information")]
    [InlineData("customer_service_communication")]
    [InlineData("one_to_one")]
    public async Task Every_consent_type_the_contract_declares_is_accepted(string type)
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PutConsentAsync(host, type, """{"granted":true}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static Task<HttpResponseMessage> PatchAsync(PersonApiHost host, string body) =>
        SendAsync(host, HttpMethod.Patch, "/person", body);

    private static Task<HttpResponseMessage> PutConsentAsync(PersonApiHost host, string type, string body) =>
        SendAsync(host, HttpMethod.Put, $"/person/consents/{type}", body);

    private static Task<HttpResponseMessage> SendAsync(
        PersonApiHost host,
        HttpMethod method,
        string path,
        string body)
    {
        var request = PersonApiHost.Authenticated(method, path);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        return host.Client.SendAsync(request, Cancellation);
    }
}
