using FinoboPlatform.Infrastructure.Persistence.Connection;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Persistence;

public sealed class EntraDatabaseTokenTests
{
    [Fact]
    public void The_token_is_requested_for_the_database_resource_and_nothing_else()
    {
        Assert.Equal(
            "https://ossrdbms-aad.database.windows.net/.default",
            EntraDatabaseToken.Scope);
        Assert.Equal([EntraDatabaseToken.Scope], EntraDatabaseToken.RequestContext.Scopes);
    }

    [Fact]
    public async Task The_access_token_is_presented_as_the_password()
    {
        var credential = new ScriptedCredential("an-access-token");

        var password = await EntraDatabaseToken.PasswordAsync(
            credential, TestContext.Current.CancellationToken);

        Assert.Equal("an-access-token", password);
        Assert.Equal([EntraDatabaseToken.Scope], credential.Requested);
    }

    [Fact]
    public async Task A_null_credential_is_refused_rather_than_dereferenced()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            EntraDatabaseToken.PasswordAsync(null!, TestContext.Current.CancellationToken).AsTask());
    }
}
