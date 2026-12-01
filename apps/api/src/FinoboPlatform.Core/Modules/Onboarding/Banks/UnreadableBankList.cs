using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Core.Modules.Onboarding.Banks;

/// <summary>Lets a request go on without a bank where the stored bank list cannot be read.</summary>
public static partial class UnreadableBankList
{
    /// <summary>The bank <paramref name="read"/> finds, or null with a warning and <paramref name="issue"/> raised where the list cannot be read.</summary>
    public static async Task<BankOption?> OrNullAsync(
        Func<Task<BankOption?>> read,
        string issue,
        IIssueReporter issues,
        ILogger logger)
    {
        try
        {
            return await read();
        }
        catch (InternalErrorException)
        {
            // The request answers anyway, so only this issue tells an operator the list is unreadable.
            const string reason = "list_unreadable";
            LogUnreadable(logger, reason);
            issues.CaptureError(issue, new Dictionary<string, object?>(StringComparer.Ordinal) { ["reason"] = reason });
            return null;
        }
    }

    [LoggerMessage(
        EventId = 112,
        Level = LogLevel.Warning,
        Message = "Request goes on without a bank {Reason}")]
    private static partial void LogUnreadable(ILogger logger, string reason);
}
