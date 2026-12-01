using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Email;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Household;

/// <summary>
/// <c>POST /household/unlink</c> against real Postgres, through <see cref="HouseholdService"/>
/// directly rather than HTTP: a placeholder's <c>platform.economy</c> rows cascade with it,
/// the caller cannot unlink themselves because they have a login, and unlinking one of two
/// children leaves the household with the other.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class HouseholdUnlinkTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unlinking_a_placeholder_adult_cascades_its_economy()
    {
        var person = await database.NewPersonAsync(Cancellation);
        await using var services = database.Scope();
        var service = UnlinkOnlyService(services.ServiceProvider);
        await service.CreateHouseholdAsync(
            person.PersonId, adults: 2, children: 0, HouseholdEconomy.None, Cancellation);

        var beforeUnlink = await service.GetHouseholdAsync(person.AuthUserId, Cancellation);
        var placeholder = beforeUnlink.Adults.Single(adult => !adult.IsSelf);

        var afterUnlink = await service.UnlinkPersonAsync(person.AuthUserId, placeholder.PersonId, Cancellation);

        Assert.Single(afterUnlink.Adults);
        Assert.Equal(0, await EconomyRowsOfAsync(placeholder.PersonId));
    }

    [Fact]
    public async Task Unlinking_the_caller_is_rejected_because_they_have_a_login()
    {
        var person = await database.NewPersonAsync(Cancellation);
        await using var services = database.Scope();
        var service = UnlinkOnlyService(services.ServiceProvider);
        await service.CreateHouseholdAsync(
            person.PersonId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);

        var error = await Assert.ThrowsAsync<BadRequestException>(
            () => service.UnlinkPersonAsync(person.AuthUserId, person.PersonId, Cancellation));

        Assert.Equal(HouseholdMessages.AdultWithLoginCannotBeUnlinked, error.Message);
    }

    [Fact]
    public async Task Unlinking_one_of_two_children_leaves_the_other()
    {
        var person = await database.NewPersonAsync(Cancellation);
        await using var services = database.Scope();
        var service = UnlinkOnlyService(services.ServiceProvider);
        await service.CreateHouseholdAsync(
            person.PersonId, adults: 1, children: 2, HouseholdEconomy.None, Cancellation);

        var beforeUnlink = await service.GetHouseholdAsync(person.AuthUserId, Cancellation);
        var removedChild = beforeUnlink.Children[0];

        var afterUnlink = await service.UnlinkPersonAsync(person.AuthUserId, removedChild.PersonId, Cancellation);

        var remainingChild = Assert.Single(afterUnlink.Children);
        Assert.NotEqual(removedChild.PersonId, remainingChild.PersonId);
    }

    private Task<int> EconomyRowsOfAsync(Guid personId) =>
        database.QueryAsServiceRole(
            services => services.Context().Economies.CountAsync(row => row.PersonId == personId, Cancellation));

    // None of this file's tests send an invite, so the fail-closed stand-in is enough —
    // it would only be reached, and only then fail loudly, if that assumption stopped holding.
    private static HouseholdService UnlinkOnlyService(IServiceProvider services) =>
        new(
            services.GetRequiredService<IHouseholdRepository>(),
            new UnconfiguredEmailClient(NullLogger<UnconfiguredEmailClient>.Instance),
            new PlusAddressPolicy(PlusAddressMode.RefuseAll),
            inviteLandingUrl: null);
}
