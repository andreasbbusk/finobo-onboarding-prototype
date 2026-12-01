using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>The household log events, written under the <see cref="HouseholdRepository"/> category.</summary>
internal static partial class HouseholdLogging
{
    // ErrorCode rather than Code: the Sentry scrubber filters an exact `code` key,
    // because that is the spelling an OTP code arrives under.

    // No person id: on the calculate route it is the case id, a bearer key to the case.
    /// <summary>Provisioning was refused.</summary>
    [LoggerMessage(
        EventId = 40,
        Level = LogLevel.Error,
        Message = "Household: provisioning was refused {ErrorCode} {DbMessage} {Hint}")]
    internal static partial void LogProvisionFailed(this ILogger logger, string? errorCode, string dbMessage, string? hint);
}
