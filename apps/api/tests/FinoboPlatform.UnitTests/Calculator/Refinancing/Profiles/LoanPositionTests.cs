using FinoboPlatform.Calculator.Refinancing.Profiles;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Profiles;

public sealed class LoanPositionTests
{
    [Fact]
    public void Shows_each_payment_to_the_nearest_krone_so_1000_5_shows_1001_and_1000_4_shows_1000()
    {
        var loan = new LoanPosition(1_000.5m, 1_000.4m);

        Assert.Equal((1_001m, 1_000m), (loan.ShownCurrentMonthlyPayment, loan.ShownNewMonthlyPayment));
    }
}
