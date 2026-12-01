namespace FinoboPlatform.Tools;

/// <summary>
/// An unknown command, a missing flag, an unparseable value — its own type so the
/// message is known to be safe to print to the terminal as-is.
/// </summary>
internal sealed class ServiceTokenUsageException(string message) : Exception(message);
