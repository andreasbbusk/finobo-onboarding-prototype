using Azure.Core;
using FinoboPlatform.Infrastructure.Persistence.Connection;
using FinoboPlatform.IntegrationTests.Harness;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>Local Postgres cannot accept an Entra token, so the tokens are the probe login's passwords.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class TokenAuthenticatedLoginTests(PlatformDatabaseFixture database)
{
    private const string Login = "probe_token_login";

    private const string First = "first-token";

    private const string Second = "second-token";

    private const string ExternalSkipReason =
        "Needs a password login, and the external server has password authentication disabled.";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact(Skip = ExternalSkipReason, SkipWhen = nameof(HarnessTarget.IsExternal), SkipType = typeof(HarnessTarget))]
    public async Task A_login_after_a_renewal_presents_the_new_token_and_an_open_connection_survives_it()
    {
        var credential = new RotatingCredential(First, Second);

        await ExecuteAsync($"create role {Login} login password '{First}'");

        try
        {
            await using var dataSource = ManagedIdentityDataSource.Create(
                LoginConnectionString(),
                credential,
                refreshInterval: TimeSpan.FromSeconds(1),
                retryInterval: TimeSpan.FromMilliseconds(50));

            // Held across the renewal: a password is read only when a physical connection opens.
            await using var established = await dataSource.OpenConnectionAsync(Cancellation);

            await ExecuteAsync($"alter role {Login} with password '{Second}'");
            await credential.SecondIssued.WaitAsync(TimeSpan.FromSeconds(20), Cancellation);

            Assert.Equal(1, await ScalarAsync(established));

            // The first is still checked out, so this one authenticates afresh.
            await using var afterRenewal = await dataSource.OpenConnectionAsync(Cancellation);

            Assert.Equal(1, await ScalarAsync(afterRenewal));
        }
        finally
        {
            await ExecuteAsync($"drop role if exists {Login}");
        }
    }

    private static async Task<int> ScalarAsync(NpgsqlConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "select 1";

        return (int)(await command.ExecuteScalarAsync(Cancellation))!;
    }

    /// <summary>The harness server as the probe login, password left to the credential.</summary>
    private string LoginConnectionString() =>
        new NpgsqlConnectionStringBuilder(database.AdministratorConnectionString)
        {
            Username = Login,
            Password = null,
        }.ConnectionString;

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdministratorConnectionString);
        await connection.OpenAsync(CancellationToken.None);

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }

    /// <summary>Hands out the first token once, then the second to every request after it.</summary>
    private sealed class RotatingCredential(string first, string second) : TokenCredential
    {
        private readonly TaskCompletionSource _second =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _issued;

        /// <summary>Completes when the second token has been handed out.</summary>
        internal Task SecondIssued => _second.Task;

        /// <inheritdoc/>
        public override AccessToken GetToken(
            TokenRequestContext requestContext,
            CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _issued) == 1)
            {
                return new AccessToken(first, DateTimeOffset.UtcNow.AddMinutes(5));
            }

            _second.TrySetResult();

            return new AccessToken(second, DateTimeOffset.UtcNow.AddMinutes(5));
        }

        /// <inheritdoc/>
        public override ValueTask<AccessToken> GetTokenAsync(
            TokenRequestContext requestContext,
            CancellationToken cancellationToken) =>
            new(GetToken(requestContext, cancellationToken));
    }
}
