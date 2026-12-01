using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinoboPlatform.Api.Modules.Onboarding.Requests;
using FinoboPlatform.ContractTests.Support.Hosts;
using Xunit;
using static FinoboPlatform.ContractTests.Support.RefinancingCalculatorBodies;

namespace FinoboPlatform.ContractTests.Modules.Onboarding;

public sealed partial class OnboardingCalculationTests
{
    [Fact]
    public async Task Expenses_with_three_decimals_are_a_bad_request_reported_under_them()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(WithFixedMonthlyExpenses("12500.005")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var error = payload.RootElement.GetProperty("error");
        Assert.Equal("bad_request", error.GetProperty("code").GetString());
        Assert.Single(
            error.GetProperty("details").GetProperty(nameof(CalculateRefinancingRequest.FixedMonthlyExpenses)).EnumerateArray());
        Assert.Empty(host.HubSpotUpload.Calculations);
    }

    [Theory]
    [InlineData("-1", HttpStatusCode.BadRequest)]
    [InlineData("-0.01", HttpStatusCode.BadRequest)]
    [InlineData("-0", HttpStatusCode.OK)]
    [InlineData("0", HttpStatusCode.OK)]
    [InlineData("1000000", HttpStatusCode.OK)]
    [InlineData("1000000.01", HttpStatusCode.BadRequest)]
    [InlineData("1000000.00000000000001", HttpStatusCode.BadRequest)]
    [InlineData("1000001", HttpStatusCode.BadRequest)]
    [InlineData("\"12500\"", HttpStatusCode.BadRequest)]
    public async Task The_request_bounds_the_fixed_expenses(string expenses, HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(WithFixedMonthlyExpenses(expenses)));

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(expected == HttpStatusCode.OK, host.HubSpotUpload.Calculations.Count == 1);
    }

    /// <summary>The request carrying <paramref name="expenses"/>, raw JSON.</summary>
    private static string WithFixedMonthlyExpenses(string expenses)
    {
        var body = JsonNode.Parse(RequestBody())!;
        body["fixedMonthlyExpenses"] = JsonNode.Parse(expenses);

        return body.ToJsonString();
    }
}
