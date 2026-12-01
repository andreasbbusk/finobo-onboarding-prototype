namespace FinoboPlatform.Migrator;

/// <summary>An operator mistake: an unknown argument, or configuration that is not there.</summary>
internal sealed class MigratorUsageException(string message) : Exception(message);
