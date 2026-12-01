namespace FinoboPlatform.Api;

/// <summary>Environment names beyond the three ASP.NET Core defines, and the outbound stand-in rule keyed on them.</summary>
public static class PlatformEnvironments
{
    /// <summary>
    /// The automated-test environment. Minimum log level <c>None</c>: a line per assertion buries failures.
    /// </summary>
    public const string Test = "Test";

    /// <summary>Whether a host with no mail or SMS credentials may log the message instead of sending it.</summary>
    /// <returns>True in Development and Test only; Staging is a "no".</returns>
    internal static bool LogsInsteadOfSending(IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);

        return environment.IsDevelopment() || environment.IsEnvironment(Test);
    }
}
