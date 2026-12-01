using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.HubSpotUpload.Writes;
using Xunit;
using static FinoboPlatform.ContractTests.Support.RefinancingCalculatorBodies;

namespace FinoboPlatform.ContractTests.Modules.Onboarding;

public sealed partial class OnboardingCalculationTests
{
    [Fact]
    public async Task Salaries_are_stored_and_queued_in_whole_kroner_with_their_net()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        // 35000.5 rounds up to 35001; rounding half to even would give 35000.
        using var response = await SendAsync(host, Proved(WithSalaries(adults: 2, "35000.5", "19600")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new MonthlySalary(35_001m, 23_440m), host.Households.RequestedEconomy?.FirstAdultSalary);
        Assert.Equal(new MonthlySalary(19_600m, 13_767m), host.Households.RequestedEconomy?.SecondAdultSalary);
        var properties = QueuedProperties(host);
        Assert.Equal(
            ["35001", "23440", "19600", "13767"],
            [
                properties[ContactPropertyNames.FirstAdultGrossSalary],
                properties[ContactPropertyNames.FirstAdultNetSalary],
                properties[ContactPropertyNames.SecondAdultGrossSalary],
                properties[ContactPropertyNames.SecondAdultNetSalary],
            ]);
    }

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
    [InlineData("null")]
    [InlineData("""{"firstAdultGrossMonthlySalary":null,"secondAdultGrossMonthlySalary":null}""")]
    public async Task Without_salaries_none_are_stored_or_queued(string income)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(WithIncome(adults: 2, income)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HouseholdEconomy.None, host.Households.RequestedEconomy);
        Assert.DoesNotContain(ContactPropertyNames.FirstAdultGrossSalary, QueuedProperties(host).Keys);
    }

    [Theory]
    [InlineData("-0")]
    [InlineData("-0.0")]
    public async Task A_salary_of_negative_zero_is_accepted_and_queued_as_0(string salary)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(WithSalaries(adults: 2, salary, salary)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var properties = QueuedProperties(host);
        Assert.Equal(
            ["0", "0", "0", "0"],
            [
                properties[ContactPropertyNames.FirstAdultGrossSalary],
                properties[ContactPropertyNames.FirstAdultNetSalary],
                properties[ContactPropertyNames.SecondAdultGrossSalary],
                properties[ContactPropertyNames.SecondAdultNetSalary],
            ]);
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
