using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Primitives;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Household;

/// <summary>
/// A duplicate person email on link and person patch is a 400, never a 500.
/// Signup-with-token is <c>OnboardingCreateAccountInviteTests</c>.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class HouseholdPersonEmailUniquenessTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Linking_a_person_with_an_email_already_in_use_is_a_bad_request()
    {
        var owner = await database.NewPersonAsync(Cancellation);
        var takenBy = await database.NewPersonAsync(Cancellation);
        var takenEmail = await EmailOfAsync(takenBy.PersonId);

        await using var services = database.Scope();
        var repository = services.ServiceProvider.GetRequiredService<IHouseholdRepository>();
        await repository.CreateAsync(
            owner.PersonId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);

        var command = new HouseholdMember(
            IsChild: false,
            FirstName: null,
            LastName: null,
            DateOfBirth: null,
            JobTitle: null,
            HiredOn: null,
            Email: takenEmail,
            Phone: null,
            IsPartTime: false,
            GrossIncomeMonthly: null,
            NetIncomeMonthly: null);

        var failure = await Assert.ThrowsAsync<BadRequestException>(
            () => repository.LinkAsync(owner.AuthUserId, command, Cancellation));

        Assert.Equal(HouseholdMessages.EmailAlreadyInUse, failure.Message);
    }

    [Fact]
    public async Task Patching_a_members_email_to_one_already_in_use_is_a_bad_request()
    {
        var owner = await database.NewPersonAsync(Cancellation);
        var takenBy = await database.NewPersonAsync(Cancellation);
        var takenEmail = await EmailOfAsync(takenBy.PersonId);

        await using var services = database.Scope();
        var repository = services.ServiceProvider.GetRequiredService<IHouseholdRepository>();
        await repository.CreateAsync(
            owner.PersonId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);

        var placeholder = new HouseholdMember(
            IsChild: false,
            FirstName: "Bo",
            LastName: "Hansen",
            DateOfBirth: null,
            JobTitle: null,
            HiredOn: null,
            Email: null,
            Phone: null,
            IsPartTime: false,
            GrossIncomeMonthly: null,
            NetIncomeMonthly: null);

        var memberId = await repository.LinkAsync(owner.AuthUserId, placeholder, Cancellation);

        var patch = new HouseholdPersonPatch { Email = new PatchValue<string?>(true, takenEmail) };

        var failure = await Assert.ThrowsAsync<BadRequestException>(
            () => repository.PatchPersonAsync(owner.AuthUserId, memberId, patch, Cancellation));

        Assert.Equal(HouseholdMessages.EmailAlreadyInUse, failure.Message);
    }

    private Task<string> EmailOfAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.Email!)
            .SingleAsync(Cancellation));
}
