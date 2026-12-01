using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Onboarding;

/// <summary><c>POST /onboarding/fixed-expenses-estimate</c> at the wire: no credential, the household's formula.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class OnboardingFixedExpensesEstimateTests
{
    private const string EstimatePath = "/onboarding/fixed-expenses-estimate";

    private const string TwoAdultsThreeChildren = """{"adults":2,"children":3}""";

    // A household income of 76 000 kr., split 50 000 and 26 000 where there are two adults, or either part alone.
    [Theory]
    [InlineData(1, 0, "76000", "null", 19_275)]
    [InlineData(1, 1, "76000", "null", 21_616)]
    [InlineData(1, 3, "76000", "null", 25_128)]
    [InlineData(2, 0, "50000", "26000", 22_148)]
    [InlineData(2, 1, "50000", "26000", 24_585)]
    [InlineData(2, 3, "50000", "26000", 24_733)]
    [InlineData(2, 3, "50000", "null", 20_368)]
    [InlineData(2, 3, "null", "26000", 16_338)]
    [InlineData(2, 3, "null", "null", 11_973)]
    public async Task The_estimate_is_the_household_formula_over_the_salaries_given(
        int adults, int children, string firstAdult, string secondAdult, int expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        var (status, body) = await EstimateAsync(
            host, WithSalaries($$"""{"adults":{{adults}},"children":{{children}}}""", firstAdult, secondAdult));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(expected, FixedMonthlyExpenses(body));
    }

    [Theory]
    [InlineData($$"""{"household":{{TwoAdultsThreeChildren}}}""")]
    [InlineData($$"""{"household":{{TwoAdultsThreeChildren}},"income":null}""")]
    public async Task Without_income_the_estimate_is_the_base_alone(string request)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        var (status, body) = await EstimateAsync(host, request);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(11_973, FixedMonthlyExpenses(body));
    }

    [Fact]
    public async Task A_second_salary_for_a_household_of_one_is_a_bad_request_reported_under_it()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        var (status, body) = await EstimateAsync(host, WithSalaries("""{"adults":1,"children":0}""", "35000", "19600"));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        using var payload = JsonDocument.Parse(body);
        var error = payload.RootElement.GetProperty("error");
        Assert.Equal("bad_request", error.GetProperty("code").GetString());
        Assert.Single(error.GetProperty("details").GetProperty("Income.SecondAdultGrossMonthlySalary").EnumerateArray());
    }

    [Theory]
    [InlineData("-0.01", HttpStatusCode.BadRequest)]
    [InlineData("-0", HttpStatusCode.OK)]
    [InlineData("0", HttpStatusCode.OK)]
    [InlineData("10000000", HttpStatusCode.OK)]
    [InlineData("10000000.01", HttpStatusCode.BadRequest)]
    [InlineData("10000000.00000000000001", HttpStatusCode.BadRequest)]
    public async Task The_request_bounds_each_salary(string salary, HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        var (first, _) = await EstimateAsync(host, WithSalaries(TwoAdultsThreeChildren, salary, "null"));
        var (second, _) = await EstimateAsync(host, WithSalaries(TwoAdultsThreeChildren, "null", salary));

        Assert.Equal((expected, expected), (first, second));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"adults":3,"children":0}""")]
    [InlineData("""{"adults":1,"children":11}""")]
    public async Task A_missing_or_out_of_range_household_is_refused(string household)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        var (status, _) = await EstimateAsync(host, WithSalaries(household, "76000", "null"));

        Assert.Equal(HttpStatusCode.BadRequest, status);
    }

    /// <summary>The request for <paramref name="household"/> carrying each salary, raw JSON.</summary>
    private static string WithSalaries(string household, string firstAdult, string secondAdult) =>
        $$$"""
        {"household":{{{household}}},"income":{"firstAdultGrossMonthlySalary":{{{firstAdult}}},"secondAdultGrossMonthlySalary":{{{secondAdult}}}}}
        """;

    private static decimal FixedMonthlyExpenses(string body) =>
        JsonNode.Parse(body)!["fixedMonthlyExpenses"]!.GetValue<decimal>();

    private static async Task<(HttpStatusCode Status, string Body)> EstimateAsync(OnboardingApiHost host, string body)
    {
        using var request = OnboardingApiHost.Anonymous(HttpMethod.Post, EstimatePath, body);
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }
}
