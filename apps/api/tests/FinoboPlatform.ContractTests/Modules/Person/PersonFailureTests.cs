using System.Net;
using System.Text;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Errors;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Person;

/// <summary>
/// What the person endpoints answer when the store cannot serve them: no person row is a 404, and a
/// refused write (403) and an unclassified failure (500) on the same route rule out a blanket 404.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class PersonFailureTests
{
    private const string ProfileNotFound =
        "Person not found — complete signup before accessing your profile";

    private const string UpdateProfileNotFound =
        "Person not found — complete signup before updating your profile";

    private const string ConsentListNotFound =
        "Person not found — complete signup before accessing consents";

    private const string ConsentPersonNotFound =
        "Person not found — complete signup before recording consent";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reading_the_profile_of_a_caller_with_no_person_row_is_a_404()
    {
        await using var host = await PersonApiHost.StartAsync();
        host.Repository.Profile = null;

        using var response = await SendAsync(host, HttpMethod.Get, "/person");
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("not_found", envelope.Code);
        Assert.Equal(ProfileNotFound, envelope.Message);
        Assert.Null(envelope.Details);
    }

    [Fact]
    public async Task Updating_the_profile_of_a_caller_with_no_person_row_is_a_404()
    {
        await using var host = await PersonApiHost.StartAsync();
        host.Repository.Profile = null;

        using var response = await SendAsync(host, HttpMethod.Patch, "/person", """{"city":"Aarhus"}""");
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("not_found", envelope.Code);
        Assert.Equal(UpdateProfileNotFound, envelope.Message);
        Assert.Null(envelope.Details);
    }

    [Fact]
    public async Task Listing_consents_for_a_caller_with_no_person_row_is_a_404()
    {
        await using var host = await PersonApiHost.StartAsync();
        host.Repository.Recorded = null;

        using var response = await SendAsync(host, HttpMethod.Get, "/person/consents");
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("not_found", envelope.Code);
        Assert.Equal(ConsentListNotFound, envelope.Message);
        Assert.Null(envelope.Details);
    }

    [Fact]
    public async Task Recording_a_consent_for_a_caller_with_no_person_row_is_a_404()
    {
        await using var host = await PersonApiHost.StartAsync();
        host.Repository.Profile = null;

        using var response = await SendAsync(
            host, HttpMethod.Put, "/person/consents/one_to_one", """{"granted":false}""");
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("not_found", envelope.Code);
        Assert.Equal(ConsentPersonNotFound, envelope.Message);
    }

    [Fact]
    public async Task A_write_the_database_refuses_is_a_403_and_not_a_500()
    {
        await using var host = await PersonApiHost.StartAsync();
        host.Repository.Failure = new ForbiddenException();

        using var response = await SendAsync(host, HttpMethod.Patch, "/person", """{"city":"Aarhus"}""");
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("forbidden", envelope.Code);
        Assert.Equal(ForbiddenException.DefaultMessage, envelope.Message);
        Assert.Null(envelope.Details);
    }

    [Fact]
    public async Task An_unclassified_store_failure_stays_the_opaque_500()
    {
        await using var host = await PersonApiHost.StartAsync();
        host.Repository.Failure = new InvalidOperationException("the connection went away");

        using var response = await SendAsync(host, HttpMethod.Patch, "/person", """{"city":"Aarhus"}""");
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("internal_error", envelope.Code);
        Assert.Equal(InternalErrorException.DefaultMessage, envelope.Message);
    }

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
}
