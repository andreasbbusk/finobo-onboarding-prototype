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

/// <summary><c>HouseholdService.LeaveAsync</c> against real Postgres, through the service rather than HTTP.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class HouseholdLeaveTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Leaving_when_another_adult_has_a_login_clears_the_callers_household()
    {
        var stayer = await database.NewPersonAsync(Cancellation);
        var leaver = await database.NewPersonAsync(Cancellation);
        await using var services = database.Scope();
        var service = LeaveOnlyService(services.ServiceProvider);
        var householdId = await service.CreateHouseholdAsync(
            stayer.PersonId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);
        await LinkLoggedInPartnerAsync(householdId, leaver.PersonId);

        await service.LeaveAsync(leaver.AuthUserId, Cancellation);

        var remaining = await service.GetHouseholdAsync(stayer.AuthUserId, Cancellation);
        Assert.Equal(householdId, remaining.Id);
        Assert.Equal(Assert.Single(remaining.Adults).PersonId, stayer.PersonId);

        var repaired = await service.GetHouseholdAsync(leaver.AuthUserId, Cancellation);
        Assert.NotEqual(householdId, repaired.Id);
        Assert.Equal(leaver.PersonId, Assert.Single(repaired.Adults).PersonId);
        Assert.Empty(repaired.Children);
    }

    [Fact]
    public async Task Leaving_as_the_last_adult_with_a_login_is_rejected()
    {
        var person = await database.NewPersonAsync(Cancellation);
        await using var services = database.Scope();
        var service = LeaveOnlyService(services.ServiceProvider);
        await service.CreateHouseholdAsync(
            person.PersonId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);

        var error = await Assert.ThrowsAsync<BadRequestException>(
            () => service.LeaveAsync(person.AuthUserId, Cancellation));

        Assert.Equal(HouseholdMessages.LastAdultWithLoginCannotLeave, error.Message);
    }

    /// <summary>A second real, auth-backed person linked directly into <paramref name="householdId"/>.</summary>
    private async Task LinkLoggedInPartnerAsync(Guid householdId, Guid partnerPersonId) =>
        await database.ModifyAsServiceRole(
            context => context.People
                .Where(person => person.Id == partnerPersonId)
                .ExecuteUpdateAsync(set => set.SetProperty(person => person.HouseholdId, householdId), Cancellation),
            Cancellation);

    // Neither test sends an invite, so the fail-closed stand-in is enough.
    private static HouseholdService LeaveOnlyService(IServiceProvider services) =>
        new(
            services.GetRequiredService<IHouseholdRepository>(),
            new UnconfiguredEmailClient(NullLogger<UnconfiguredEmailClient>.Instance),
            new PlusAddressPolicy(PlusAddressMode.RefuseAll),
            inviteLandingUrl: null);
}
