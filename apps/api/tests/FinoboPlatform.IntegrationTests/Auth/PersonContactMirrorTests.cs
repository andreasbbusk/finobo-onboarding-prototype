using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Auth;

/// <summary>Against Postgres, because the <c>authenticated</c> grant withholds the column it writes.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PersonContactMirrorTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Mirroring_writes_the_address_and_leaves_the_number_as_it_is()
    {
        var person = await database.NewPersonAsync(Cancellation);
        await database.StampContactAsync(person.PersonId, "gammel@finobo.dk", "+4520000043", Cancellation);

        var found = await MirrorEmailAsync(person.AuthUserId, "ny@finobo.dk");
        var stored = await RowAsync(person.PersonId);

        Assert.True(found);
        Assert.Equal("ny@finobo.dk", stored.Email);
        Assert.Equal("+4520000043", stored.Phone);
    }

    [Fact]
    public async Task Mirroring_an_account_with_no_person_row_reports_that_it_found_none()
    {
        Assert.False(await MirrorEmailAsync(Guid.NewGuid(), "ingen@finobo.dk"));
    }

    [Fact]
    public async Task Mirroring_reaches_only_the_row_the_account_is_attached_to()
    {
        var mine = await database.NewPersonAsync(Cancellation);
        var theirs = await database.NewPersonAsync(Cancellation);
        var before = await RowAsync(theirs.PersonId);

        await MirrorEmailAsync(mine.AuthUserId, "kun.min@finobo.dk");

        Assert.Equal(before.Email, (await RowAsync(theirs.PersonId)).Email);
    }

    private async Task<bool> MirrorEmailAsync(Guid authUserId, string? email)
    {
        await using var scope = database.Scope();

        return await scope.ServiceProvider
            .GetRequiredService<IPersonContactMirror>()
            .MirrorEmailAsync(authUserId, email, Cancellation);
    }

    private Task<Infrastructure.Persistence.Entities.Person> RowAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .AsNoTracking()
            .SingleAsync(person => person.Id == personId, Cancellation));
}
