namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>Names the database an external run creates and drops, and refuses any other, the deployed one included.</summary>
internal static class HarnessDatabaseName
{
    /// <summary>What every database an external run owns starts with.</summary>
    internal const string Prefix = "harness_";

    /// <summary>The database a deployment applies the schema to, which no run may ever touch.</summary>
    internal const string Deployed = "platform";

    /// <summary>A fresh name, dated so a database a crashed run leaked says when it leaked.</summary>
    internal static string New() =>
        EnsureOwned($"{Prefix}{DateTimeOffset.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}"[..40]);

    /// <summary>Returns <paramref name="name"/> when it is one this harness created.</summary>
    /// <exception cref="InvalidOperationException">It is the deployed database, or not the harness's own.</exception>
    internal static string EnsureOwned(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (string.Equals(name, Deployed, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"The integration harness refuses to touch the database '{Deployed}': it is the deployed one.");
        }

        if (!name.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"The integration harness only creates and drops databases named '{Prefix}…', not '{name}'.");
        }

        return name;
    }
}
