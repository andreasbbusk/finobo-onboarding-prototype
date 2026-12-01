using FinoboPlatform.Migrator;
using Npgsql;
using Xunit;

namespace FinoboPlatform.UnitTests.Migrator;

public sealed class MigratorSettingsTests
{
    private static readonly Dictionary<string, string> ManagedIdentity = new(StringComparer.Ordinal)
    {
        ["Migrator__Host"] = "finobo.postgres.database.azure.com",
        ["Migrator__Database"] = "platform",
        ["Migrator__ManagedIdentityClientId"] = "11111111-2222-3333-4444-555555555555",
        ["Migrator__ManagedIdentityPrincipal"] = "finobo-migrator",
    };

    [Fact]
    public void A_configured_connection_string_is_used_as_it_stands()
    {
        var settings = MigratorSettings.From(Reading(new() { ["ConnectionStrings__Platform"] = "Host=db" }));

        Assert.Equal("Host=db", settings.ConnectionString);
        Assert.Null(settings.ManagedIdentityClientId);
    }

    [Fact]
    public void A_connection_string_outranks_the_managed_identity_values()
    {
        var both = new Dictionary<string, string>(ManagedIdentity, StringComparer.Ordinal)
        {
            ["ConnectionStrings__Platform"] = "Host=db",
        };

        Assert.Null(MigratorSettings.From(Reading(both)).ManagedIdentityClientId);
    }

    [Fact]
    public void The_managed_identity_values_build_a_connection_string_with_no_password()
    {
        var settings = MigratorSettings.From(Reading(ManagedIdentity));
        var connection = new NpgsqlConnectionStringBuilder(settings.ConnectionString);

        Assert.Equal("finobo.postgres.database.azure.com", connection.Host);
        Assert.Equal("platform", connection.Database);
        Assert.Equal("finobo-migrator", connection.Username);
        Assert.Null(connection.Password);
        Assert.Equal(SslMode.VerifyFull, connection.SslMode);
        Assert.Equal("11111111-2222-3333-4444-555555555555", settings.ManagedIdentityClientId);
    }

    [Fact]
    public void The_maintenance_database_keeps_the_server_the_login_and_the_identity()
    {
        var settings = MigratorSettings.From(Reading(ManagedIdentity)).ForMaintenanceDatabase();
        var connection = new NpgsqlConnectionStringBuilder(settings.ConnectionString);

        Assert.Equal("postgres", connection.Database);
        Assert.Equal("finobo.postgres.database.azure.com", connection.Host);
        Assert.Equal("finobo-migrator", connection.Username);
        Assert.Equal(SslMode.VerifyFull, connection.SslMode);
        Assert.Equal("11111111-2222-3333-4444-555555555555", settings.ManagedIdentityClientId);
    }

    [Theory]
    [InlineData("Migrator__Host")]
    [InlineData("Migrator__Database")]
    [InlineData("Migrator__ManagedIdentityClientId")]
    [InlineData("Migrator__ManagedIdentityPrincipal")]
    public void One_missing_managed_identity_value_is_a_usage_mistake_that_names_them_all(string missing)
    {
        var partial = new Dictionary<string, string>(ManagedIdentity, StringComparer.Ordinal);
        partial.Remove(missing);

        var failure = Assert.Throws<MigratorUsageException>(() => MigratorSettings.From(Reading(partial)));

        Assert.Contains(missing, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_connection_string_falls_through_rather_than_being_used()
    {
        var blank = new Dictionary<string, string>(ManagedIdentity, StringComparer.Ordinal)
        {
            ["ConnectionStrings__Platform"] = "   ",
        };

        Assert.NotNull(MigratorSettings.From(Reading(blank)).ManagedIdentityClientId);
    }

    private static Func<string, string?> Reading(Dictionary<string, string> values) =>
        name => values.GetValueOrDefault(name);
}
