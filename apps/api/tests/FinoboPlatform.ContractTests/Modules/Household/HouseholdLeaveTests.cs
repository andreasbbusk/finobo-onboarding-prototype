using System.Net;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Modules.Household;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Household;

/// <summary>Guards are asserted in <see cref="FinoboPlatform.ContractTests.Auth.AuthGuardContractTests"/>, same as every other household route.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class HouseholdLeaveTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Leaving_as_the_last_adult_with_a_login_is_rejected()
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var response = await LeaveAsync(host);
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", envelope.Code);
        Assert.Equal(HouseholdMessages.LastAdultWithLoginCannotLeave, envelope.Message);
    }

    [Fact]
    public async Task Leaving_when_another_adult_has_a_login_succeeds()
    {
        await using var host = await HouseholdApiHost.StartAsync();
        GiveSecondAdultALogin(host);

        using var response = await LeaveAsync(host);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    /// <summary>A logged-in second adult, as an earlier accept would leave.</summary>
    private static void GiveSecondAdultALogin(HouseholdApiHost host)
    {
        var household = host.Repository.Household!;
        var members = household.Members.ToList();
        var index = members.FindIndex(member => member.PersonId == ScriptedHouseholdRepository.SecondAdultPersonId);
        members[index] = members[index] with { HasLogin = true };

        host.Repository.Household = household with { Members = members };
    }

    private static async Task<HttpResponseMessage> LeaveAsync(HouseholdApiHost host)
    {
        using var request = HouseholdApiHost.Authenticated(HttpMethod.Post, "/household/leave");

        return await host.Client.SendAsync(request, Cancellation);
    }
}
