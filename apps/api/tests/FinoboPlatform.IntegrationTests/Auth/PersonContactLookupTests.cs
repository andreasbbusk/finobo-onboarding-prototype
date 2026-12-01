using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Auth;

/// <summary>The caller's contact read against Postgres.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PersonContactLookupTests(PlatformDatabaseFixture database)
{
    private const string Phone = "+4522334455";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_phone_reads_as_confirmed_only_once_it_is_stamped(bool stamped)
    {
        // One address per case: platform.person allows one row per address.
        var email = $"{Guid.NewGuid():N}@finobo.dk";
        var person = await database.NewPersonAsync(Cancellation);
        await database.StampContactAsync(person.PersonId, email, Phone, Cancellation);
        if (stamped)
        {
            await database.ConfirmPhoneAsync(person.PersonId, Cancellation);
        }

        await using var services = database.Scope();
        var contact = await services.ServiceProvider.GetRequiredService<IPersonContactLookup>()
            .FindContactAsync(person.AuthUserId, Cancellation);

        Assert.Equal(new PersonContact(email, Phone, PhoneConfirmed: stamped), contact);
    }
}
