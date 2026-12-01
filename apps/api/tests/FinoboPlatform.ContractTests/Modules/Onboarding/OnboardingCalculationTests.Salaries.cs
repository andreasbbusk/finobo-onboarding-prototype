using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinoboPlatform.ContractTests.Support.Hosts;
using Xunit;
using static FinoboPlatform.ContractTests.Support.RefinancingCalculatorBodies;

namespace FinoboPlatform.ContractTests.Modules.Onboarding;

public sealed partial class OnboardingCalculationTests
{
    [Fact]
    public async Task A_second_salary_for_a_household_of_one_is_a_bad_request_reported_under_it()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(WithSalaries(adults: 1, "35000", "19600")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var error = payload.RootElement.GetProperty("error");
        Assert.Equal("bad_request", error.GetProperty("code").GetString());
        Assert.Single(error.GetProperty("details").GetProperty("Income.SecondAdultGrossMonthlySalary").EnumerateArray());
    }

    [Theory]
    [InlineData("-0.01", HttpStatusCode.BadRequest)]
    [InlineData("0", HttpStatusCode.OK)]
    [InlineData("10000000", HttpStatusCode.OK)]
    [InlineData("10000000.01", HttpStatusCode.BadRequest)]
    [InlineData("10000000.00000000000001", HttpStatusCode.BadRequest)]
    [InlineData("\"35000\"", HttpStatusCode.BadRequest)]
    public async Task The_request_bounds_each_salary(string salary, HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var first = await SendAsync(host, Proved(WithSalaries(adults: 2, salary, "null")));
        using var second = await SendAsync(host, Proved(WithSalaries(adults: 2, "null", salary)));

        Assert.Equal((expected, expected), (first.StatusCode, second.StatusCode));
    }

    /// <summary>The request for a household of <paramref name="adults"/> carrying each salary, raw JSON.</summary>
    private static string WithSalaries(int adults, string firstAdult, string secondAdult) =>
        WithIncome(
            adults,
            $$"""{"firstAdultGrossMonthlySalary":{{firstAdult}},"secondAdultGrossMonthlySalary":{{secondAdult}}}""");

    /// <summary>The request for a household of <paramref name="adults"/> carrying <paramref name="income"/>, raw JSON.</summary>
    private static string WithIncome(int adults, string income)
    {
        var body = JsonNode.Parse(RequestBody())!;
        body["household"]!["adults"] = adults;
        body["income"] = JsonNode.Parse(income);

        return body.ToJsonString();
    }
}
