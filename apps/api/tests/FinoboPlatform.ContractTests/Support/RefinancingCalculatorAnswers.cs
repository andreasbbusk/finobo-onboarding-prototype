using System.Text.Json.Nodes;
using FinoboPlatform.Core.Modules.Calculators;

namespace FinoboPlatform.ContractTests.Support;

/// <summary>Reads a calculator response back: the figures and loan counts both refinancing routes answer.</summary>
internal static class RefinancingCalculatorAnswers
{
    /// <summary>The figures a calculator response carries, read by their wire names.</summary>
    internal static RefinancingFigures FiguresOf(JsonObject body) =>
        new()
        {
            CurrentMonthlyPayment = Figure(body, "currentMonthlyPayment"),
            NewMonthlyPayment = Figure(body, "newMonthlyPayment"),
            MonthlySavings = Figure(body, "monthlySavings"),
            YearlySavings = Figure(body, "yearlySavings"),
            DebtReduction = Figure(body, "debtReduction"),
            FreeEquity = Figure(body, "freeEquity"),
            LoanToValue = Figure(body, "loanToValue"),
        };

    /// <summary>The loan counts a calculator response carries.</summary>
    internal static LoanCounts LoanCountsOf(JsonObject body) =>
        new(body["currentLoanCount"]!.GetValue<int>(), body["newLoanCount"]!.GetValue<int>());

    private static decimal Figure(JsonObject body, string wireName) => body[wireName]!.GetValue<decimal>();
}
