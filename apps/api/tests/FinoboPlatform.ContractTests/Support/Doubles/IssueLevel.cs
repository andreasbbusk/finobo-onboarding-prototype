namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>How loud a captured issue was.</summary>
internal enum IssueLevel
{
    /// <summary>An anomaly the request survived.</summary>
    Warning,

    /// <summary>A failure the request could not repair.</summary>
    Error,
}
