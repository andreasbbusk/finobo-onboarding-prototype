using FinoboPlatform.Api.Modules.Person.Responses;
using FinoboPlatform.Core.Modules.Person;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Person;

/// <summary>
/// Nested household <c>economy</c> and <c>GET /person/{id}/economy</c> are the current
/// pair; history is a separate response.
/// </summary>
public sealed class EconomyResponseTests
{
    [Fact]
    public void Nested_economy_is_the_current_pair_only()
    {
        var current = EconomyResponse.From(new CurrentIncome(45_000m, 28_000m));

        Assert.Equal(45_000m, current.GrossIncomeMonthly);
        Assert.Equal(28_000m, current.NetIncomeMonthly);
    }

    [Fact]
    public void History_is_every_recorded_figure_oldest_first()
    {
        var snapshot = EconomySnapshot.Of([40_000m, 45_000m], [25_000m, 28_000m]);

        var history = EconomyHistoryResponse.From(snapshot!);

        Assert.Equal([40_000m, 45_000m], history.GrossIncomeHistory);
        Assert.Equal([25_000m, 28_000m], history.NetIncomeHistory);
    }
}
