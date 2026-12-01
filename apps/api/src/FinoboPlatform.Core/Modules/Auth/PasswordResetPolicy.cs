namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>The password reset's limits; constants because moving one is a security decision.</summary>
public static class PasswordResetPolicy
{
    /// <summary>How long an open reset stays redeemable.</summary>
    public static TimeSpan FlowTtl { get; } = TimeSpan.FromMinutes(15);

    /// <summary>Wrong codes one reset takes before every later attempt on it is refused.</summary>
    public static int MaxAttempts => 5;

    // Enforced by the contract, so a wrong-length paste is a 400 rather than a spent attempt.
    /// <summary>Digits in the code the provider mails.</summary>
    public const int CodeLength = 8;
}
