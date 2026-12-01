using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using Xunit;
using CoreHousehold = FinoboPlatform.Core.Modules.Household.Household;

namespace FinoboPlatform.ContractTests.Modules.Household;

/// <summary>
/// <c>POST /household/link</c> as a client sees it: an adult or a child lands on the
/// stored household when there is room, and a cap already at its limit is a 409.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class HouseholdLinkTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Linking_an_adult_with_room_in_the_cap_is_ok()
    {
        await using var host = await HouseholdApiHost.StartAsync();
        host.Repository.Household = OneAdultHousehold();

        using var response = await LinkAsync(host, """{"is_child":false}""");
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var payload = JsonDocument.Parse(body);
        Assert.Equal(2, payload.RootElement.GetProperty("adults").GetArrayLength());
    }

    [Fact]
    public async Task Linking_a_child_with_room_in_the_cap_is_ok()
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var response = await LinkAsync(host, """{"is_child":true}""");
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var payload = JsonDocument.Parse(body);
        Assert.Equal(2, payload.RootElement.GetProperty("children").GetArrayLength());
    }

    [Fact]
    public async Task Linking_a_child_who_is_eighteen_or_above_lands_in_children()
    {
        await using var host = await HouseholdApiHost.StartAsync();
        var dateOfBirth = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-20)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var response = await LinkAsync(
            host,
            $$"""{"is_child":true,"date_of_birth":"{{dateOfBirth}}"}""");
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var payload = JsonDocument.Parse(body);
        var linked = payload.RootElement.GetProperty("children").EnumerateArray()
            .Single(child => child.GetProperty("date_of_birth").GetString() == dateOfBirth);

        Assert.True(linked.GetProperty("is_eighteen_or_above").GetBoolean());
    }

    [Fact]
    public async Task A_third_adult_is_a_conflict()
    {
        // The stored fixture already has two adults, so the default state is the cap.
        await using var host = await HouseholdApiHost.StartAsync();

        using var response = await LinkAsync(host, """{"is_child":false}""");
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("conflict", envelope.Code);
    }

    /// <summary>The stored fixture, minus the second adult, so a link has room for one more.</summary>
    private static CoreHousehold OneAdultHousehold()
    {
        var stored = ScriptedHouseholdRepository.StoredHousehold();

        return stored with { Members = [.. stored.Members.Where(member => member.IsSelf)] };
    }

    private static Task<HttpResponseMessage> LinkAsync(HouseholdApiHost host, string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/household/link");
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {HouseholdApiHost.BearerToken}");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        return host.Client.SendAsync(request, Cancellation);
    }
}
