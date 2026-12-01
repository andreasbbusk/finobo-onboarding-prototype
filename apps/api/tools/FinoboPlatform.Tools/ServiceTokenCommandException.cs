namespace FinoboPlatform.Tools;

/// <summary>An operation failed underneath the CLI, named with the command that provoked it.</summary>
internal sealed class ServiceTokenCommandException(string message, Exception innerException)
    : Exception(message, innerException);
