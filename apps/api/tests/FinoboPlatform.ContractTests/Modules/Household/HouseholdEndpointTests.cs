using System.Net;
using System.Text;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Household;

/// <summary>
/// <c>GET /household</c> as a client sees it: the stored fixture byte for byte, a
/// caller with no household yet, a caller with no person row, and a refused read.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class HouseholdEndpointTests
{
    /// <summary>
    /// The whole body the stored fixture produces, byte for byte rather than field by
    /// field. Ages and seniority are filled from the same snapshot the endpoint builds,
    /// so the spelling stays pinned without a frozen clock. Arithmetic is checked in
    /// <c>HouseholdSnapshotTests</c>.
    /// </summary>
    private static string StoredBody
    {
        get
        {
            var snapshot = HouseholdSnapshot.Of(ScriptedHouseholdRepository.StoredHousehold());
            var caller = snapshot.Adults[0];
            var child = snapshot.Children[0];

            return $$"""{"id":"3a9f7b1c-8e2d-4c6a-9b0f-1d4e6a2c8f51","adults":[{"id":"3a9f7b1c-8e2d-4c6a-9b0f-1d4e6a2c8f52","first_name":"Aase","last_name":"Jensen","date_of_birth":"1996-09-03","age":{{caller.Age}},"is_eighteen_or_above":{{JsonBool(caller.IsEighteenOrAbove)}},"is_part_time":false,"job_title":"Sygeplejerske","hired_on":"2021-09-03","seniority_years":{{caller.SeniorityYears}},"economy":{"gross_income_monthly":45000,"net_income_monthly":28000},"email":"aase@finobo.dk","phone":"+4512345678","has_login":true,"is_self":true},{"id":"3a9f7b1c-8e2d-4c6a-9b0f-1d4e6a2c8f53","first_name":null,"last_name":null,"date_of_birth":null,"age":null,"is_eighteen_or_above":false,"is_part_time":false,"job_title":null,"hired_on":null,"seniority_years":null,"economy":{"gross_income_monthly":0,"net_income_monthly":0},"email":null,"phone":null,"has_login":false,"is_self":false}],"children":[{"id":"3a9f7b1c-8e2d-4c6a-9b0f-1d4e6a2c8f54","first_name":"Bo","last_name":"Jensen","date_of_birth":"2016-09-03","age":{{child.Age}},"is_eighteen_or_above":{{JsonBool(child.IsEighteenOrAbove)}},"is_part_time":true,"job_title":null,"hired_on":null,"seniority_years":null,"economy":null,"email":null,"phone":null,"has_login":false,"is_self":false}],"invite":null}""";
        }
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Answers_the_stored_household_byte_for_byte()
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var response = await SendAsync(host, HouseholdApiHost.Authenticated());
        string body = await TextAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(StoredBody, body);
    }

    [Fact]
    public async Task A_caller_with_no_household_yet_gets_one_adult()
    {
        await using var host = await HouseholdApiHost.StartAsync();
        host.Repository.Household = null;

        using var response = await SendAsync(host, HouseholdApiHost.Authenticated());
        string body = await TextAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var payload = JsonDocument.Parse(body);
        var root = payload.RootElement;
        var adult = Assert.Single(root.GetProperty("adults").EnumerateArray());

        Assert.Equal(ScriptedHouseholdRepository.CallerPersonId, adult.GetProperty("id").GetGuid());
        Assert.True(adult.GetProperty("is_self").GetBoolean());
        Assert.Empty(root.GetProperty("children").EnumerateArray());
    }

    [Fact]
    public async Task A_caller_with_no_person_row_is_not_found()
    {
        await using var host = await HouseholdApiHost.StartAsync();
        host.Repository.Household = null;
        host.Repository.HasPerson = false;

        using var response = await SendAsync(host, HouseholdApiHost.Authenticated());
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("not_found", envelope.Code);
        Assert.Equal(AuthMessages.PersonNotFound, envelope.Message);
    }

    [Fact]
    public async Task A_refused_read_is_a_server_error_rather_than_the_onboarding_404()
    {
        await using var host = await HouseholdApiHost.StartAsync();
        host.Repository.ReadFailure = new InternalErrorException(HouseholdMessages.ReadFailed);

        using var response = await SendAsync(host, HouseholdApiHost.Authenticated());
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("internal_error", envelope.Code);
        Assert.Equal(HouseholdMessages.ReadFailed, envelope.Message);
    }

    private static string JsonBool(bool value) => value ? "true" : "false";

    private static async Task<HttpResponseMessage> SendAsync(HouseholdApiHost host, HttpRequestMessage request)
    {
        using (request)
        {
            return await host.Client.SendAsync(request, Cancellation);
        }
    }

    /// <summary>
    /// The response as bytes rather than a parsed document — the escaping and the null
    /// spellings are invisible once <see cref="System.Text.Json.JsonDocument"/> has read them.
    /// </summary>
    private static async Task<string> TextAsync(HttpResponseMessage response) =>
        Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync(Cancellation));
}
