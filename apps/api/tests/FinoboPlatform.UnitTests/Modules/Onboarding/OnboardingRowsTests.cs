using System.Text.Json.Nodes;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Onboarding;

public sealed class OnboardingRowsTests
{
    [Fact]
    public void A_loans_monthly_payment_is_written_in_whole_kroner_as_the_calculation_rounds_it()
    {
        var car = new OnboardingLoan(Guid.Empty, LoanCategories.CarLoan, 80_000m, 4m, 10, null, null, null, null, null, null)
        {
            MonthlyPayment = 812.6m,
        };

        var rows = JsonNode.Parse(OnboardingRows.Loans([car, car with { MonthlyPayment = null }]))!.AsArray();

        Assert.Equal([813m, null], rows.Select(row => row!["monthly_payment"]?.GetValue<decimal>()));
    }
}
