using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Auth;

/// <summary>The address-to-account read against real rows.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PersonAccountLookupTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Finds_the_person_and_the_account_the_address_is_registered_on()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var address = await AddressOfAsync(person.PersonId);

        var found = await LookUpAsync(address);

        Assert.Equal(person.PersonId, found?.PersonId);
        Assert.Equal(person.AuthUserId, found?.AccountId);
    }

    [Fact]
    public async Task Matches_without_regard_to_the_case_the_caller_typed()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var address = await AddressOfAsync(person.PersonId);

        var found = await LookUpAsync(address.ToUpperInvariant());

        Assert.Equal(person.PersonId, found?.PersonId);
    }

    [Fact]
    public async Task Answers_nothing_for_an_address_no_row_carries()
    {
        Assert.Null(await LookUpAsync($"{Guid.NewGuid():N}@finobo.dk"));
    }

    // An abandoned registration leaves a row with no login (D143); a reset there has no account.
    [Fact]
    public async Task Answers_nothing_for_a_row_that_has_no_account_attached()
    {
        var unlinked = await database.NewUnlinkedPersonAsync(Cancellation);
        var address = await AddressOfAsync(unlinked);

        Assert.Null(await LookUpAsync(address));
    }

    // Under `ILike` the underscore is a wildcard, and the lookup would match both rows.
    [Fact]
    public async Task Reads_an_underscore_in_the_local_part_as_a_character_rather_than_a_wildcard()
    {
        var stamp = Guid.NewGuid().ToString("N");
        var underscored = await database.NewPersonAsync(Cancellation);
        var wildcarded = await database.NewPersonAsync(Cancellation);

        await MoveAsync(underscored.PersonId, $"a_b{stamp}@finobo.dk");
        await MoveAsync(wildcarded.PersonId, $"axb{stamp}@finobo.dk");

        var found = await LookUpAsync($"a_b{stamp}@finobo.dk");

        Assert.Equal(underscored.PersonId, found?.PersonId);
    }

    private async Task<RegisteredPerson?> LookUpAsync(string address)
    {
        await using var services = database.Scope();

        return await services.ServiceProvider
            .GetRequiredService<IPersonAccountLookup>()
            .FindByAddressAsync(address, Cancellation);
    }

    private Task<string> AddressOfAsync(Guid personId) =>
        database.QueryAsServiceRole(async services => await services.Context().People
            .AsNoTracking()
            .Where(person => person.Id == personId)
            .Select(person => person.Email!)
            .SingleAsync(Cancellation));

    /// <summary>Puts the address on the row, past the mirror that normally would.</summary>
    private Task<int> MoveAsync(Guid personId, string address) =>
        database.QueryAsServiceRole(async services =>
        {
            var context = services.Context();
            var row = await context.People.SingleAsync(person => person.Id == personId, Cancellation);
            row.Email = address;

            return await context.SaveChangesAsync(Cancellation);
        });
}
