using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Auth;

/// <summary>Against Postgres, because the unique index on <c>auth_user_id</c> is what makes the link safe.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PersonProvisionerTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Provisioning_writes_the_names_and_contact_the_caller_supplied()
    {
        var identity = NewIdentity();

        var personId = await database.ProvisionAsync(identity, Cancellation);
        var stored = await RowAsync(personId);

        Assert.Equal(identity.AuthUserId, stored.AuthUserId);
        Assert.Equal(identity.Contact.Email, stored.Email);
        Assert.Equal(identity.Contact.Phone, stored.Phone);
        Assert.Equal("Ada", stored.FirstName);
        Assert.Equal("Lovelace", stored.LastName);
        Assert.Null(stored.PhoneConfirmedAt);
        Assert.Null(stored.OnboardingCompletedAt);
    }

    [Fact]
    public async Task Provisioning_the_same_account_twice_answers_the_first_row_and_writes_no_second()
    {
        var identity = NewIdentity();

        var first = await database.ProvisionAsync(identity, Cancellation);
        var second = await database.ProvisionAsync(identity with { FirstName = "Grace" }, Cancellation);

        Assert.Equal(first, second);
        Assert.Equal(1, await RowsForAsync(identity.AuthUserId));

        Assert.Equal("Ada", (await RowAsync(first)).FirstName);
    }

    [Fact]
    public async Task Two_provisionings_racing_on_one_account_leave_exactly_one_row()
    {
        var identity = NewIdentity();

        var raced = await Task.WhenAll(
            database.ProvisionAsync(identity, Cancellation),
            database.ProvisionAsync(identity, Cancellation));

        Assert.Equal(raced[0], raced[1]);
        Assert.Equal(1, await RowsForAsync(identity.AuthUserId));
    }

    [Fact]
    public async Task Linking_attaches_an_account_to_a_person_that_has_none_without_writing_a_second_row()
    {
        var personId = await database.NewUnlinkedPersonAsync(Cancellation);
        var authUserId = Guid.NewGuid();

        await database.LinkAsync(personId, authUserId, Cancellation);

        Assert.Equal(authUserId, (await RowAsync(personId)).AuthUserId);
        Assert.Equal(1, await RowsForAsync(authUserId));
    }

    [Fact]
    public async Task Linking_a_second_account_to_a_linked_person_is_refused_and_leaves_the_first_attached()
    {
        var personId = await database.NewUnlinkedPersonAsync(Cancellation);
        var first = Guid.NewGuid();
        await database.LinkAsync(personId, first, Cancellation);

        await Assert.ThrowsAsync<ConflictException>(
            () => database.LinkAsync(personId, Guid.NewGuid(), Cancellation));

        Assert.Equal(first, (await RowAsync(personId)).AuthUserId);
    }

    [Fact]
    public async Task Linking_under_an_address_the_person_no_longer_holds_is_refused_and_leaves_the_row_unlinked()
    {
        var personId = await database.NewUnlinkedPersonAsync(Cancellation);

        await Assert.ThrowsAsync<ConflictException>(
            () => database.LinkAsync(personId, Guid.NewGuid(), "foerste.modtager@example.com", Cancellation));

        Assert.Null((await RowAsync(personId)).AuthUserId);
    }

    [Fact]
    public async Task Linking_matches_the_persons_address_whatever_the_case()
    {
        var personId = await database.NewUnlinkedPersonAsync(Cancellation);
        var email = (await RowAsync(personId)).Email!;
        var authUserId = Guid.NewGuid();

        await database.LinkAsync(personId, authUserId, email.ToUpperInvariant(), Cancellation);

        Assert.Equal(authUserId, (await RowAsync(personId)).AuthUserId);
    }

    [Fact]
    public async Task Linking_to_a_person_that_does_not_exist_is_refused()
    {
        await Assert.ThrowsAsync<ConflictException>(
            () => database.LinkAsync(Guid.NewGuid(), Guid.NewGuid(), Cancellation));
    }

    [Fact]
    public async Task Detaching_nulls_the_account_and_keeps_the_person_row()
    {
        var identity = NewIdentity();
        var personId = await database.ProvisionAsync(identity, Cancellation);

        await database.UnlinkAsync(identity.AuthUserId, Cancellation);
        var stored = await RowAsync(personId);

        Assert.Null(stored.AuthUserId);
        Assert.Equal(identity.Contact.Email, stored.Email);
    }

    [Fact]
    public async Task A_detached_person_can_be_provisioned_for_a_new_account_without_reviving_the_old_row()
    {
        var identity = NewIdentity();
        await database.ProvisionAsync(identity, Cancellation);
        await database.UnlinkAsync(identity.AuthUserId, Cancellation);

        var second = await database.ProvisionAsync(NewIdentity(), Cancellation);

        Assert.Equal(0, await RowsForAsync(identity.AuthUserId));
        Assert.NotNull(await RowAsync(second));
    }

    private static ProvisionedIdentity NewIdentity() =>
        new(
            Guid.NewGuid(),
            new PersonContact($"{Guid.NewGuid():N}@example.com", "+4520000042"),
            "Ada",
            "Lovelace");

    private Task<Infrastructure.Persistence.Entities.Person> RowAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .AsNoTracking()
            .SingleAsync(person => person.Id == personId, Cancellation));

    private Task<int> RowsForAsync(Guid authUserId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .AsNoTracking()
            .CountAsync(person => person.AuthUserId == authUserId, Cancellation));
}
