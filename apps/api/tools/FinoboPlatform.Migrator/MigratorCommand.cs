namespace FinoboPlatform.Migrator;

/// <summary>What the runner was asked to do.</summary>
/// <param name="SeedDevelopmentData">Apply the development seed after the schema.</param>
/// <param name="RuntimePrincipal">
/// The login to give the application role's memberships, or null to grant none.
/// </param>
internal sealed record MigratorCommand(bool SeedDevelopmentData, string? RuntimePrincipal)
{
    private const string SeedFlag = "--seed";

    private const string PrincipalFlag = "--grant-principal";

    /// <summary>The usage text, printed on a mistake rather than left to a stack trace.</summary>
    internal const string Usage =
        $"""
        Applies the platform schema to the database named by the configuration.

        Usage: FinoboPlatform.Migrator [{SeedFlag}] [{PrincipalFlag} <login>]

          {SeedFlag}                     also apply the development seed
          {PrincipalFlag} <login>  give <login> the application role's memberships

        Configuration: ConnectionStrings__Platform, or Migrator__Host,
        Migrator__Database, Migrator__ManagedIdentityClientId and
        Migrator__ManagedIdentityPrincipal together.
        """;

    /// <summary>Reads the command line.</summary>
    /// <exception cref="MigratorUsageException">An unknown argument, or a flag with no value.</exception>
    internal static MigratorCommand Parse(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var seed = false;
        string? principal = null;

        for (var index = 0; index < arguments.Count; index++)
        {
            switch (arguments[index])
            {
                case SeedFlag:
                    seed = true;
                    break;
                case PrincipalFlag:
                    principal = ValueAfter(arguments, index++);
                    break;
                default:
                    throw new MigratorUsageException($"Unknown argument '{arguments[index]}'.");
            }
        }

        return new MigratorCommand(seed, principal);
    }

    private static string ValueAfter(IReadOnlyList<string> arguments, int flag) =>
        flag + 1 < arguments.Count && !arguments[flag + 1].StartsWith("--", StringComparison.Ordinal)
            ? arguments[flag + 1]
            : throw new MigratorUsageException($"'{arguments[flag]}' needs a value.");
}
