using FinoboPlatform.Migrator;
using Xunit;

namespace FinoboPlatform.UnitTests.Migrator;

public sealed class MigratorCommandTests
{
    [Fact]
    public void No_arguments_asks_for_the_schema_and_nothing_else()
    {
        var command = MigratorCommand.Parse([]);

        Assert.False(command.SeedDevelopmentData);
        Assert.Null(command.RuntimePrincipal);
    }

    [Fact]
    public void The_seed_flag_asks_for_the_development_data()
    {
        Assert.True(MigratorCommand.Parse(["--seed"]).SeedDevelopmentData);
    }

    [Fact]
    public void The_principal_flag_takes_the_login_after_it()
    {
        Assert.Equal("finobo-api", MigratorCommand.Parse(["--grant-principal", "finobo-api"]).RuntimePrincipal);
    }

    [Fact]
    public void Both_flags_together_ask_for_both()
    {
        var command = MigratorCommand.Parse(["--seed", "--grant-principal", "finobo-api"]);

        Assert.True(command.SeedDevelopmentData);
        Assert.Equal("finobo-api", command.RuntimePrincipal);
    }

    [Fact]
    public void A_principal_flag_with_no_value_is_a_usage_mistake()
    {
        Assert.Throws<MigratorUsageException>(() => MigratorCommand.Parse(["--grant-principal"]));
    }

    [Fact]
    public void A_principal_flag_followed_by_another_flag_is_a_usage_mistake()
    {
        Assert.Throws<MigratorUsageException>(
            () => MigratorCommand.Parse(["--grant-principal", "--seed"]));
    }

    [Fact]
    public void An_unknown_argument_is_a_usage_mistake_that_names_it()
    {
        var failure = Assert.Throws<MigratorUsageException>(() => MigratorCommand.Parse(["--wipe"]));

        Assert.Contains("--wipe", failure.Message, StringComparison.Ordinal);
    }
}
