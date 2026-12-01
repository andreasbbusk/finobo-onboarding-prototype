using FinoboPlatform.Migrator;
using Xunit;

namespace FinoboPlatform.UnitTests.Migrator;

public sealed class AssumedRolePreprocessorTests
{
    [Fact]
    public void A_script_is_entered_as_the_role_and_left_as_the_connecting_one()
    {
        var processed = new AssumedRolePreprocessor("finobo_owner").Process("create table t ();");

        Assert.StartsWith("set local role finobo_owner;", processed, StringComparison.Ordinal);
        Assert.EndsWith("reset role;", processed, StringComparison.Ordinal);
        Assert.Contains("create table t ();", processed, StringComparison.Ordinal);
    }

    [Fact]
    public void The_original_script_survives_unchanged_between_them()
    {
        const string script = "do $$ begin perform 1; end $$;";

        var processed = new AssumedRolePreprocessor("finobo_definer").Process(script);
        var lines = processed.Split(Environment.NewLine);

        Assert.Equal("set local role finobo_definer;", lines[0]);
        Assert.Equal(script, string.Join(Environment.NewLine, lines[1..^1]));
        Assert.Equal("reset role;", lines[^1]);
    }
}
