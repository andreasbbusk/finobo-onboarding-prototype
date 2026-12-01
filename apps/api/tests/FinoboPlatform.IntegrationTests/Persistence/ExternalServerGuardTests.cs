using FinoboPlatform.IntegrationTests.Harness;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>The guards that keep an external run off what it did not create, checked before any connection.</summary>
public sealed class ExternalServerGuardTests
{
    [Theory]
    [InlineData("platform")]
    [InlineData("PLATFORM")]
    [InlineData("Platform")]
    public void The_deployed_database_is_refused_whatever_its_case(string name)
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => HarnessDatabaseName.EnsureOwned(name));

        Assert.Contains("deployed", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("postgres")]
    [InlineData("probe_invariant")]
    [InlineData("platform_harness_")]
    public void A_database_the_harness_did_not_name_is_refused(string name)
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => HarnessDatabaseName.EnsureOwned(name));

        Assert.Contains(name, refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_fresh_name_is_the_harness_own_and_fits_a_postgres_identifier()
    {
        var name = HarnessDatabaseName.New();

        Assert.StartsWith(HarnessDatabaseName.Prefix, name, StringComparison.Ordinal);
        Assert.Equal(name, HarnessDatabaseName.EnsureOwned(name));
        Assert.True(name.Length <= 63, name);
    }

    [Fact]
    public void No_server_named_means_the_container()
    {
        Assert.Null(ExternalServerSettings.From(_ => null));
        Assert.Null(ExternalServerSettings.From(_ => "  "));
    }

    [Fact]
    public void A_server_named_without_its_logins_is_refused_naming_the_missing_one()
    {
        var refusal = Assert.Throws<InvalidOperationException>(() =>
            ExternalServerSettings.From(variable => variable == HarnessTarget.ServerVariable ? "db.example" : null));

        Assert.Contains("FINOBO_HARNESS_ADMIN_PRINCIPAL", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.1:55434")]
    [InlineData("localhost")]
    [InlineData("LOCALHOST:5432")]
    [InlineData("::1")]
    [InlineData("[::1]:5432")]
    public void A_rehearsal_password_is_accepted_for_a_loopback_host_and_drops_tls_to_prefer(string host)
    {
        var settings = ExternalServerSettings.From(Variables(host, rehearsalPassword: "rehearsal"));

        Assert.Equal(SslMode.Prefer, settings?.SslMode);
    }

    [Theory]
    [InlineData("db.example")]
    [InlineData("db.example:5432")]
    [InlineData("10.0.0.4")]
    [InlineData("localhost.example.com")]
    [InlineData("[2001:db8::1]:5432")]
    [InlineData("localhost,db.example")]
    [InlineData("[::1],db.example")]
    [InlineData("[::1]:5432,db.example:5432")]
    [InlineData("[::1]evil.com")]
    public void A_rehearsal_password_is_refused_for_any_other_host(string host)
    {
        var refusal = Assert.Throws<InvalidOperationException>(
            () => ExternalServerSettings.From(Variables(host, rehearsalPassword: "rehearsal")));

        Assert.Contains(ExternalServerSettings.RehearsalPasswordVariable, refusal.Message, StringComparison.Ordinal);
        Assert.Contains(host, refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_a_rehearsal_password_any_host_is_accepted_with_full_tls_verification()
    {
        var settings = ExternalServerSettings.From(Variables("db.example", rehearsalPassword: null));

        Assert.Equal(SslMode.VerifyFull, settings?.SslMode);
    }

    private static Func<string, string?> Variables(string host, string? rehearsalPassword) =>
        variable => variable switch
        {
            HarnessTarget.ServerVariable => host,
            ExternalServerSettings.RehearsalPasswordVariable => rehearsalPassword,
            _ => $"value-of-{variable}",
        };
}
