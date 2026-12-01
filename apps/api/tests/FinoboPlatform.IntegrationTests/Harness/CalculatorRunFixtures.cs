using FinoboPlatform.Infrastructure.Persistence.Rpc;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>Hand-written <c>create_calculator_run</c> arguments, for a test that writes a run without the engine.</summary>
internal static class CalculatorRunFixtures
{
    /// <summary><c>p_refinancing</c> for every hand-written run: 7,200 a month today, 2,000 saved.</summary>
    internal const string FiguresJson =
        """
        {"rules_version":"1","current_monthly_payment":7200,"new_monthly_payment":5200,
         "monthly_savings":2000,"yearly_savings":24000,"debt_reduction":0,"free_equity":1950000,"loan_to_value":0.371}
        """;

    /// <summary>A run with a placeholder audit and <see cref="FiguresJson"/>.</summary>
    internal static CalculatorRunWrite Run { get; } = new(
        InputJson: """{"property":{"value":3100000}}""",
        OutputJson: """{"current":{"monthlyPayment":7200}}""",
        RefinancingJson: FiguresJson);
}
