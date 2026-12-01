using System.Reflection;

namespace FinoboPlatform.Migrator;

/// <summary>The embedded SQL the runner carries, grouped by phase.</summary>
internal static class SchemaScripts
{
    /// <summary>The role every schema script runs as, and therefore the owner of what it creates.</summary>
    internal const string OwnerRole = "finobo_owner";

    /// <summary>The seed's role, because under forced row level security no policy admits the owner.</summary>
    internal const string SeedRole = "finobo_definer";

    private const string Root = "FinoboPlatform.Migrator.Sql.";

    /// <summary>The assembly the scripts are read out of.</summary>
    internal static Assembly Source { get; } = typeof(SchemaScripts).Assembly;

    /// <summary>Roles, memberships and the identity schema. Runs as the connecting administrator.</summary>
    internal static Func<string, bool> Bootstrap { get; } = In(nameof(Bootstrap));

    /// <summary>The platform schema.</summary>
    internal static Func<string, bool> Schema { get; } = In(nameof(Schema));

    /// <summary>Forced row level security and the definer's ownership, after the schema exists.</summary>
    internal static Func<string, bool> Hardening { get; } = In(nameof(Hardening));

    /// <summary>Development data, applied only when it is asked for.</summary>
    internal static Func<string, bool> Seed { get; } = In(nameof(Seed));

    /// <summary>The post-condition, asserted after every run.</summary>
    internal static Func<string, bool> Invariant { get; } = In(nameof(Invariant));

    /// <summary>Every script the assembly carries, in the order a full run applies them.</summary>
    internal static IReadOnlyList<string> AllInOrder() =>
        [.. Source.GetManifestResourceNames()
            .Where(name => name.StartsWith(Root, StringComparison.Ordinal))
            .OrderBy(Phase)
            .ThenBy(name => name, StringComparer.Ordinal)];

    /// <summary>Where a script sits in the run, so a listing reads in execution order.</summary>
    internal static int Phase(string name) =>
        Bootstrap(name) ? 0
        : Schema(name) ? 1
        : Hardening(name) ? 2
        : Seed(name) ? 3
        : 4;

    private static Func<string, bool> In(string folder) =>
        name => name.StartsWith($"{Root}{folder}.", StringComparison.Ordinal);
}
