namespace FinoboPlatform.Infrastructure.Http;

/// <summary>Validates shared HTTP retry configuration.</summary>
internal static class HttpRetryConfiguration
{
    /// <summary>Requires a retry count accepted by Polly.</summary>
    internal static void RequireRetryCountPollyAccepts(int attempts, string optionPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(optionPath);

        // Polly validates this when the pipeline is first built, which is the first
        // request the client serves. Validate now so a bad deployment refuses to start.
        if (attempts < 1)
        {
            throw new InvalidOperationException(
                $"{optionPath} is {attempts}; Polly accepts 1 or more. "
                + "Retries cannot be switched off through this option.");
        }
    }
}
