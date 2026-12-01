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

    /// <summary>A read was refused.</summary>
    [LoggerMessage(
        EventId = 41,
        Level = LogLevel.Error,
        Message = "Household: a read was refused {ErrorCode} {DbMessage} {Hint}")]
    internal static partial void LogReadFailed(this ILogger logger, string? errorCode, string dbMessage, string? hint);

    /// <summary>A link write was refused.</summary>
    [LoggerMessage(
        EventId = 42,
        Level = LogLevel.Error,
        Message = "Household: a link write was refused {AuthUserId} {ErrorCode} {DbMessage} {Hint}")]
    internal static partial void LogLinkFailed(this ILogger logger, Guid authUserId, string? errorCode, string dbMessage, string? hint);

    /// <summary>A member patch was refused.</summary>
    [LoggerMessage(
        EventId = 43,
        Level = LogLevel.Error,
        Message = "Household: a member patch was refused {PersonId} {ErrorCode} {DbMessage} {Hint}")]
    internal static partial void LogPatchFailed(this ILogger logger, Guid personId, string? errorCode, string dbMessage, string? hint);

    /// <summary>An unlink write was refused.</summary>
    [LoggerMessage(
        EventId = 44,
        Level = LogLevel.Error,
        Message = "Household: an unlink write was refused {PersonId} {ErrorCode} {DbMessage} {Hint}")]
    internal static partial void LogUnlinkFailed(this ILogger logger, Guid personId, string? errorCode, string dbMessage, string? hint);

    /// <summary>A send-invite write was refused.</summary>
    [LoggerMessage(
        EventId = 45,
        Level = LogLevel.Error,
        Message = "Household: a send-invite write was refused {AuthUserId} {ErrorCode} {DbMessage} {Hint}")]
    internal static partial void LogSendInviteFailed(this ILogger logger, Guid authUserId, string? errorCode, string dbMessage, string? hint);

    /// <summary>A revoke-invite write was refused.</summary>
    [LoggerMessage(
        EventId = 46,
        Level = LogLevel.Error,
        Message = "Household: a revoke-invite write was refused {AuthUserId} {ErrorCode} {DbMessage} {Hint}")]
    internal static partial void LogRevokeInviteFailed(this ILogger logger, Guid authUserId, string? errorCode, string dbMessage, string? hint);

    /// <summary>An invite landing lookup was refused.</summary>
    [LoggerMessage(
        EventId = 47,
        Level = LogLevel.Error,
        Message = "Household: an invite landing lookup was refused {ErrorCode} {DbMessage} {Hint}")]
    internal static partial void LogInviteLandingFailed(this ILogger logger, string? errorCode, string dbMessage, string? hint);

    /// <summary>An accept-invite write was refused.</summary>
    [LoggerMessage(
        EventId = 48,
        Level = LogLevel.Error,
        Message = "Household: an accept-invite write was refused {AuthUserId} {ErrorCode} {DbMessage} {Hint}")]
    internal static partial void LogAcceptInviteFailed(this ILogger logger, Guid authUserId, string? errorCode, string dbMessage, string? hint);

    /// <summary>A leave write was refused.</summary>
    [LoggerMessage(
        EventId = 50,
        Level = LogLevel.Error,
        Message = "Household: a leave write was refused {AuthUserId} {ErrorCode} {DbMessage} {Hint}")]
    internal static partial void LogLeaveFailed(this ILogger logger, Guid authUserId, string? errorCode, string dbMessage, string? hint);

    /// <summary>An invitee lookup for signup was refused.</summary>
    [LoggerMessage(
        EventId = 51,
        Level = LogLevel.Error,
        Message = "Household: an invitee lookup for signup was refused {ErrorCode} {DbMessage} {Hint}")]
    internal static partial void LogInviteeLookupFailed(this ILogger logger, string? errorCode, string dbMessage, string? hint);
}
