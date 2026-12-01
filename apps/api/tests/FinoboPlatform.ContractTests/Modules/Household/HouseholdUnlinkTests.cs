using System.Net;
using System.Text;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Modules.Household;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Household;

/// <summary>
/// <c>POST /household/unlink</c> as a client sees it: a placeholder adult is removed
/// from the stored household, a member with their own login cannot be unlinked from
/// this route, and an unknown id is a 404. Guards are asserted in
/// <see cref="FinoboPlatform.ContractTests.Auth.AuthGuardContractTests"/>, same as
/// every other household route.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class HouseholdUnlinkTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unlinking_a_placeholder_adult_leaves_one_fewer()
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var response = await UnlinkAsync(host, ScriptedHouseholdRepository.SecondAdultPersonId);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var payload = JsonDocument.Parse(body);
        Assert.Equal(1, payload.RootElement.GetProperty("adults").GetArrayLength());
    }

    [Fact]
    public async Task Unlinking_a_member_with_their_own_login_is_rejected()
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var response = await UnlinkAsync(host, ScriptedHouseholdRepository.CallerPersonId);
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", envelope.Code);
        Assert.Equal(HouseholdMessages.AdultWithLoginCannotBeUnlinked, envelope.Message);
    }

    [Fact]
    public async Task Unlinking_an_unknown_id_is_not_found()
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var response = await UnlinkAsync(host, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static Task<HttpResponseMessage> UnlinkAsync(HouseholdApiHost host, Guid personId)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/household/unlink");
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {HouseholdApiHost.BearerToken}");
        request.Content = new StringContent($$"""{"person_id":"{{personId}}"}""", Encoding.UTF8, "application/json");

        return host.Client.SendAsync(request, Cancellation);
    }
}
