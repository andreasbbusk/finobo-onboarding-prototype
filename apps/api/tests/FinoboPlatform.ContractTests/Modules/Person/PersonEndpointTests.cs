using System.Net;
using System.Text;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Modules.Person;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Person;

/// <summary>
/// The four person endpoints as a client sees them: what they answer, and what
/// credentials they insist on first.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class PersonEndpointTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reading_the_profile_answers_the_seven_contract_keys_without_the_id()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await SendAsync(host, HttpMethod.Get, "/person");
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            ["first_name", "last_name", "address", "zip_code", "city", "email", "phone"],
            body.EnumerateObject().Select(property => property.Name));
        Assert.Equal("Åse", body.GetProperty("first_name").GetString());
        Assert.Equal(2100, body.GetProperty("zip_code").GetInt32());
    }

    [Fact]
    public async Task Updating_the_profile_answers_with_the_id_the_read_omits()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await SendAsync(host, HttpMethod.Patch, "/person", """{"first_name":"Åse"}""");
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PersonApiHost.StoredProfile.Id, body.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Danish_text_reaches_the_wire_unescaped()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await SendAsync(host, HttpMethod.Get, "/person");
        var bytes = await response.Content.ReadAsByteArrayAsync(Cancellation);
        var text = Encoding.UTF8.GetString(bytes);

        Assert.Contains("\"Bjørnholm-Ærø\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u00", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Listing_consents_answers_one_entry_per_type_in_display_order()
    {
        await using var host = await PersonApiHost.StartAsync();
        host.Repository.Recorded = [new ConsentDecision(ConsentType.OneToOne, true)];

        using var response = await SendAsync(host, HttpMethod.Get, "/person/consents");
        var consents = (await BodyAsync(response)).GetProperty("consents");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            ["marketing_information", "customer_service_communication", "one_to_one"],
            consents.EnumerateArray().Select(entry => entry.GetProperty("consent_type").GetString()));
        Assert.Equal(
            [false, false, true],
            consents.EnumerateArray().Select(entry => entry.GetProperty("granted").GetBoolean()));
    }

    [Fact]
    public async Task Recording_a_consent_passes_the_path_type_and_the_preference_centre_source()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await SendAsync(
            host, HttpMethod.Put, "/person/consents/customer_service_communication", """{"granted":true}""");
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("customer_service_communication", body.GetProperty("consent_type").GetString());
        Assert.True(body.GetProperty("granted").GetBoolean());
        Assert.Equal(
            (ConsentType.CustomerServiceCommunication, true, "preference_center"),
            host.Repository.LastAppend);
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Every_route_acts_for_the_authenticated_caller(string method, string path, string? body)
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await SendAsync(host, new HttpMethod(method), path, body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PersonApiHost.CallerId, host.Repository.LastAuthUserId);
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Every_route_refuses_an_anonymous_caller(string method, string path, string? body)
    {
        await using var host = await PersonApiHost.StartAsync();
        using var request = Request(new HttpMethod(method), path, body);

        using var response = await host.Client.SendAsync(request, Cancellation);
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("unauthorized", envelope.Code);
        Assert.Null(envelope.Details);
    }

    [Fact]
    public async Task An_anonymous_caller_sending_an_invalid_body_is_refused_before_it_is_validated()
    {
        await using var host = await PersonApiHost.StartAsync();
        using var request = Request(HttpMethod.Patch, "/person", "{}");

        using var response = await host.Client.SendAsync(request, Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>Every route, with a body where the method takes one.</summary>
    public static TheoryData<string, string, string?> Routes => new()
    {
        { "GET", "/person", null },
        { "PATCH", "/person", """{"first_name":"Åse"}""" },
        { "GET", "/person/consents", null },
        { "PUT", "/person/consents/marketing_information", """{"granted":true}""" },
    };

    private static Task<HttpResponseMessage> SendAsync(
        PersonApiHost host,
        HttpMethod method,
        string path,
        string? body = null)
    {
        var request = PersonApiHost.Authenticated(method, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        return host.Client.SendAsync(request, Cancellation);
    }

    private static HttpRequestMessage Request(HttpMethod method, string path, string? body)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        return request;
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        return JsonDocument.Parse(body).RootElement.Clone();
    }
}
