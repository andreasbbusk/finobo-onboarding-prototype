using System.Globalization;
using System.Text.Json.Nodes;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Loans;
using Xunit;

namespace FinoboPlatform.ContractTests.Support;

/// <summary>Request bodies for <c>POST /calculators/refinancing</c> and <c>POST /onboarding/calculate</c>.</summary>
internal static class RefinancingCalculatorBodies
{
    /// <summary>What the request is asked for throughout.</summary>
    internal const decimal PropertyValue = 3_500_000;

    /// <summary>The postcode the request and its property carry, unless a case says otherwise.</summary>
    internal const int Postcode = 2300;

    /// <summary>The one loan the request carries, unless a case says otherwise.</summary>
    private const decimal RemainingDebt = 1_800_000;

    // The spec's example 1 loans in their wire spellings, so the whole route is checked against its figures.
    private const string ExampleOneLoans =
        """
        [{"category":"realkredit","remainingDebt":1800000,"interestRate":5,"remainingTermYears":25,"rateType":"fast","repayment":"afdrag"},
         {"category":"realkredit","remainingDebt":400000,"interestRate":4.2,"remainingTermYears":20,"rateType":"variabel","repayment":"afdragsfri"},
         {"category":"banklaan","remainingDebt":250000,"interestRate":7.5,"remainingTermYears":10,"rateType":"variabel","repayment":"afdrag"}]
        """;

    /// <summary>
    /// A body both routes accept: one mortgage on a property worth 3,500,000 in postcode 2300, which the signed-in route
    /// reads from the top level and the calculation from the property.
    /// </summary>
    internal static readonly string Valid = RequestBody();

    /// <summary>The request, its loans alike but for their categories.</summary>
    /// <param name="loanCategories">Each loan's category, in order; one mortgage when omitted.</param>
    /// <param name="propertyValue">The value, verbatim, so a test can send a bad one.</param>
    /// <param name="zipCode">The signed-in route's postcode as raw JSON, so a test can send a bad one.</param>
    /// <param name="valueSource">The value source as raw JSON, so a test can send a bad one.</param>
    internal static string RequestBody(
        IReadOnlyList<string>? loanCategories = null,
        string? propertyValue = null,
        string? zipCode = null,
        string valueSource = "\"" + PropertyValueSignals.Avm + "\"")
    {
        var value = propertyValue ?? PropertyValue.ToString("0", CultureInfo.InvariantCulture);
        var postcode = zipCode ?? Postcode.ToString(CultureInfo.InvariantCulture);

        return $$"""
            {"propertyValue":{{value}},"valueSource":{{valueSource}},"zipCode":{{postcode}},
             "loans":{{LoansJson(loanCategories ?? [LoanCategories.Mortgage])}},{{CalculationFields(Postcode)}}}
            """;
    }

    /// <summary>The request for the spec's example 1: its three loans and a property worth 4,000,000.</summary>
    internal static string ExampleOneBody(int postcode, string valueSource) =>
        $$"""
            {"propertyValue":4000000,"valueSource":"{{valueSource}}","zipCode":{{postcode}},"loans":{{ExampleOneLoans}},
             {{CalculationFields(postcode)}}}
            """;

    /// <summary>The request without <paramref name="field"/>.</summary>
    internal static string RequestBodyWithout(string field)
    {
        var body = JsonNode.Parse(RequestBody())!.AsObject();
        Assert.True(body.Remove(field), $"The request carries no {field} to remove.");

        return body.ToJsonString();
    }

    /// <summary>A JSON array of loans alike but for their categories.</summary>
    internal static string LoansJson(IEnumerable<string> categories) => new JsonArray([.. categories.Select(LoanOf)]).ToJsonString();

    /// <summary>A loan of <paramref name="category"/>, with the fields its kind requires and no others.</summary>
    internal static JsonObject LoanOf(string category)
    {
        var loan = new JsonObject
        {
            ["category"] = category,
            ["remainingDebt"] = RemainingDebt,
            ["interestRate"] = 4.5m,
        };

        if (WireLoanKinds.IsHomeLoan(category))
        {
            loan["remainingTermYears"] = 25;
            loan["rateType"] = LoanRateTypes.Fixed;
            loan["repayment"] = LoanRepayments.Amortising;
        }
        else
        {
            loan["monthlyPayment"] = 10_000m;
        }

        return loan;
    }

    /// <summary>The fields only the calculation reads, with marketing consent; the signed-in route ignores them.</summary>
    private static string CalculationFields(int zipCode) =>
        $$"""
        "email":"ny.kunde@finobo.dk","consents":[{"consentType":"marketing_information","granted":true}],
        "household":{"adults":2,"children":1},"property":{"address":"Njalsgade 21","zipCode":{{zipCode}},"city":"København S","propertyType":"Ejerlejlighed",
         "squareMeters":92,"estimatedValue":3450000,"bbrNumber":"100012345"}
        """;
}
