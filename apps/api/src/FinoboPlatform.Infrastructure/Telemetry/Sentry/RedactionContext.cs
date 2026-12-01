namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>Where a scrubbed value ships, which decides whether the personal tier of the rules applies.</summary>
internal enum RedactionContext
{
    /// <summary>A breadcrumb, a span, a log line: every rule applies.</summary>
    OutsideErrorEvent,

    /// <summary>An error event's own fields: only the always tier applies, so personal data stays to debug the failure.</summary>
    ErrorEvent,
}
