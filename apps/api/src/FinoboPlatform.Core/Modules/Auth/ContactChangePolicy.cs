namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>Contact-change limits; constants because moving one is a security decision.</summary>
public static class ContactChangePolicy
{
    /// <summary>How long a sent code stays valid.</summary>
    public static TimeSpan CodeTtl { get; } = TimeSpan.FromMinutes(15);

    /// <summary><see cref="CodeTtl"/> in whole minutes, as the messages state it.</summary>
    public static int CodeTtlMinutes => (int)CodeTtl.TotalMinutes;

    /// <summary>Wrong codes one flow accepts before it is refused.</summary>
    public static int MaxAttempts => 5;
}
