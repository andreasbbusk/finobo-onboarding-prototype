using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Primitives;
using FinoboPlatform.Email;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Household;

/// <summary>
/// <c>PATCH /person/{id}</c>'s income half against real Postgres, through
/// <see cref="HouseholdService"/> directly rather than HTTP: a changed income appends a
/// row rather than rewriting the first one, and a second change appends again on top of
/// both. Nothing is recorded until a patch sends a pair, and 0 is a real pair.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class HouseholdPersonPatchTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_changed_income_appends_and_a_second_change_appends_again()
    {
        var person = await database.NewPersonAsync(Cancellation);
        await using var services = database.Scope();
        var service = PatchOnlyService(services.ServiceProvider);
        await service.CreateHouseholdAsync(
            person.PersonId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);

        await service.PatchPersonAsync(person.AuthUserId, person.PersonId, IncomePatch(45_000m, 28_000m), Cancellation);
        var afterFirstPatch = await service.GetMemberIncomeAsync(person.AuthUserId, person.PersonId, Cancellation);
        var afterFirstHistory = await service.GetMemberIncomeHistoryAsync(person.AuthUserId, person.PersonId, Cancellation);

        Assert.Equal(45_000m, afterFirstPatch.GrossIncomeMonthly);
        Assert.Equal(28_000m, afterFirstPatch.NetIncomeMonthly);
        Assert.Equal([45_000m], afterFirstHistory.GrossIncomeHistory);
        Assert.Equal([28_000m], afterFirstHistory.NetIncomeHistory);

        await service.PatchPersonAsync(person.AuthUserId, person.PersonId, IncomePatch(50_000m, 30_000m), Cancellation);
        var afterSecondPatch = await service.GetMemberIncomeAsync(person.AuthUserId, person.PersonId, Cancellation);
        var afterSecondHistory = await service.GetMemberIncomeHistoryAsync(person.AuthUserId, person.PersonId, Cancellation);

        Assert.Equal(50_000m, afterSecondPatch.GrossIncomeMonthly);
        Assert.Equal(30_000m, afterSecondPatch.NetIncomeMonthly);
        Assert.Equal([45_000m, 50_000m], afterSecondHistory.GrossIncomeHistory);
        Assert.Equal([28_000m, 30_000m], afterSecondHistory.NetIncomeHistory);
    }

    [Fact]
    public async Task A_zero_pair_is_stored_when_the_person_has_no_row()
    {
        var person = await database.NewPersonAsync(Cancellation);
        await using var services = database.Scope();
        var service = PatchOnlyService(services.ServiceProvider);
        await service.CreateHouseholdAsync(
            person.PersonId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);

        await service.PatchPersonAsync(person.AuthUserId, person.PersonId, IncomePatch(0m, 0m), Cancellation);
        var income = await service.GetMemberIncomeAsync(person.AuthUserId, person.PersonId, Cancellation);

        Assert.Equal(0m, income.GrossIncomeMonthly);
        Assert.Equal(0m, income.NetIncomeMonthly);
    }

    [Fact]
    public async Task A_lone_net_figure_above_the_stored_gross_is_a_bad_request()
    {
        var person = await database.NewPersonAsync(Cancellation);
        await using var services = database.Scope();
        var service = PatchOnlyService(services.ServiceProvider);
        await service.CreateHouseholdAsync(
            person.PersonId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);
        await service.PatchPersonAsync(person.AuthUserId, person.PersonId, IncomePatch(30_000m, 20_000m), Cancellation);

        var netOnly = new HouseholdPersonPatch
        {
            Economy = new EconomyPatch(default, new PatchValue<decimal>(true, 40_000m)),
        };
        var refusal = await Assert.ThrowsAsync<BadRequestException>(
            () => service.PatchPersonAsync(person.AuthUserId, person.PersonId, netOnly, Cancellation));

        Assert.Equal(HouseholdMessages.EconomyNetExceedsGross, refusal.Message);
    }

    private static HouseholdPersonPatch IncomePatch(decimal gross, decimal net) =>
        new()
        {
            Economy = new EconomyPatch(
                new PatchValue<decimal>(true, gross),
                new PatchValue<decimal>(true, net)),
        };

    // This file's test never sends an invite, so the fail-closed stand-in is enough —
    // it would only be reached, and only then fail loudly, if that assumption stopped holding.
    private static HouseholdService PatchOnlyService(IServiceProvider services) =>
        new(
            services.GetRequiredService<IHouseholdRepository>(),
            new UnconfiguredEmailClient(NullLogger<UnconfiguredEmailClient>.Instance),
            new PlusAddressPolicy(PlusAddressMode.RefuseAll),
            inviteLandingUrl: null);
}
