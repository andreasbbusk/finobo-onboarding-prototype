using System.Net;
using System.Text;
using System.Text.Json;
using FinoboPlatform.Api.Modules.Person.Requests;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Modules.Household;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Household;

/// <summary>
/// <c>PATCH /person/{id}</c> and the two economy reads, against the fixture
/// <see cref="ScriptedHouseholdRepository.StoredHousehold"/>: a placeholder patches clean, a
/// logged-in member's contact fields are locked, an unknown or foreign id is a 404, and
/// nested <c>economy</c> and employment are refused on a child on both link and patch — DTO-level
/// on link, after the row loads on patch.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class HouseholdPersonRequestValidationTests
{
    private static readonly Guid MemberId = ScriptedHouseholdRepository.SecondAdultPersonId;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Nested_economy_on_a_child_link_is_rejected()
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var response = await LinkAsync(host, """{"is_child":true,"economy":{"gross_income_monthly":0}}""");
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", envelope.Code);
        Assert.Contains(
            HouseholdMessages.EconomyNotValidForChild,
            envelope.Details.ToString(),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"is_child":true,"job_title":"Elev"}""")]
    [InlineData("""{"is_child":true,"hired_on":"2025-08-01"}""")]
    public async Task Employment_on_a_child_link_is_rejected(string body)
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var response = await LinkAsync(host, body);
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(
            HouseholdMessages.EmploymentNotValidForChild,
            envelope.Details.ToString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Net_above_gross_on_nested_economy_is_rejected()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PatchMemberAsync(
            host,
            MemberId,
            """{"economy":{"gross_income_monthly":1,"net_income_monthly":2}}""");
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(
            EconomyWrite.NetExceedsGrossMessage,
            envelope.Details.ToString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nested_economy_on_an_adult_patch_is_accepted()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PatchMemberAsync(
            host,
            MemberId,
            """{"economy":{"gross_income_monthly":0,"net_income_monthly":0}}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("-0.01", HttpStatusCode.BadRequest)]
    [InlineData("10000000.01", HttpStatusCode.BadRequest)]
    [InlineData("10000000.00000000000001", HttpStatusCode.BadRequest)]
    [InlineData("-0", HttpStatusCode.OK)]
    [InlineData("0", HttpStatusCode.OK)]
    [InlineData("10000000", HttpStatusCode.OK)]
    public async Task A_patch_bounds_each_income_figure(string figure, HttpStatusCode expected)
    {
        await using var host = await PersonApiHost.StartAsync();

        using var gross = await PatchMemberAsync(host, MemberId, $$$"""{"economy":{"gross_income_monthly":{{{figure}}}}}""");
        using var net = await PatchMemberAsync(host, MemberId, $$$"""{"economy":{"net_income_monthly":{{{figure}}}}}""");

        Assert.Equal((expected, expected), (gross.StatusCode, net.StatusCode));
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("10000000.01")]
    [InlineData("10000000.00000000000001")]
    public async Task A_link_refuses_an_income_figure_out_of_range(string figure)
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var gross = await LinkAsync(host, $$$"""{"is_child":false,"economy":{"gross_income_monthly":{{{figure}}}}}""");
        using var net = await LinkAsync(host, $$$"""{"is_child":false,"economy":{"net_income_monthly":{{{figure}}}}}""");

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.BadRequest), (gross.StatusCode, net.StatusCode));
    }

    [Fact]
    public async Task Patching_a_placeholder_adult_returns_the_updated_household()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PatchMemberAsync(host, MemberId, """{"first_name":"Bo"}""");
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var payload = JsonDocument.Parse(body);
        var patched = payload.RootElement.GetProperty("adults").EnumerateArray()
            .Single(adult => adult.GetProperty("id").GetGuid() == MemberId);

        Assert.Equal("Bo", patched.GetProperty("first_name").GetString());
    }

    [Fact]
    public async Task Patching_email_on_a_member_with_their_own_login_is_rejected()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PatchMemberAsync(
            host,
            ScriptedHouseholdRepository.CallerPersonId,
            """{"email":"ny@finobo.dk"}""");
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HouseholdMessages.ContactLockedByLogin, envelope.Message);
    }

    [Fact]
    public async Task Patching_an_unknown_id_is_not_found()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PatchMemberAsync(host, Guid.NewGuid(), """{"first_name":"Bo"}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Nested_economy_on_the_fixture_child_is_rejected()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PatchMemberAsync(
            host,
            ScriptedHouseholdRepository.ChildPersonId,
            """{"economy":{"gross_income_monthly":0}}""");
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HouseholdMessages.EconomyNotValidForChild, envelope.Message);
    }

    [Theory]
    [InlineData("""{"job_title":"Elev"}""")]
    [InlineData("""{"hired_on":"2025-08-01"}""")]
    public async Task Employment_on_the_fixture_child_is_rejected(string body)
    {
        await using var host = await PersonApiHost.StartAsync();

        using var response = await PatchMemberAsync(host, ScriptedHouseholdRepository.ChildPersonId, body);
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HouseholdMessages.EmploymentNotValidForChild, envelope.Message);
    }

    [Fact]
    public async Task Economy_reads_answer_the_members_current_pair_and_history()
    {
        await using var host = await PersonApiHost.StartAsync();

        using var current = await host.Client.SendAsync(
            PersonApiHost.Authenticated(HttpMethod.Get, $"/person/{MemberId}/economy"),
            Cancellation);
        using var history = await host.Client.SendAsync(
            PersonApiHost.Authenticated(HttpMethod.Get, $"/person/{MemberId}/economy/history"),
            Cancellation);

        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);

        using var currentBody = JsonDocument.Parse(await current.Content.ReadAsStringAsync(Cancellation));
        Assert.Equal(0, currentBody.RootElement.GetProperty("gross_income_monthly").GetDecimal());
        Assert.Equal(0, currentBody.RootElement.GetProperty("net_income_monthly").GetDecimal());

        using var historyBody = JsonDocument.Parse(await history.Content.ReadAsStringAsync(Cancellation));
        Assert.Equal([0], historyBody.RootElement.GetProperty("gross_income_history").EnumerateArray()
            .Select(figure => figure.GetDecimal()));
        Assert.Equal([0], historyBody.RootElement.GetProperty("net_income_history").EnumerateArray()
            .Select(figure => figure.GetDecimal()));
    }

    private static Task<HttpResponseMessage> LinkAsync(HouseholdApiHost host, string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/household/link");
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {HouseholdApiHost.BearerToken}");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        return host.Client.SendAsync(request, Cancellation);
    }

    private static Task<HttpResponseMessage> PatchMemberAsync(PersonApiHost host, Guid memberId, string body)
    {
        var request = PersonApiHost.Authenticated(HttpMethod.Patch, $"/person/{memberId}");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        return host.Client.SendAsync(request, Cancellation);
    }
}
