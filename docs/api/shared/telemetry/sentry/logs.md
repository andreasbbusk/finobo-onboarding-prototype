# Logs

Every line the host's [level filters](../logging.md#levels-and-the-one-api-that-sets-them) let through,
`Information` and up under the category floors, also goes to Sentry's OTLP logs endpoint,
`.../api/{project}/integration/otlp/v1/logs`, with the traces' address and header. Both hosts chain
`AddPlatformLogExport` onto `AddPlatformTracing`: OpenTelemetry's `ILogger` provider, and where a DSN is
set, `SentryLogExporter` behind a batch processor, so the scrub runs on the export thread. The JSON
console to Log Analytics is unchanged, and a log line is still never an Issue: `MinimumEventLevel`
stays `None`.

**The message is rendered from the scrubbed values.** `SentryLogScrubber` makes `SentrySpanScrubber`'s
calls on every attribute, so a placeholder's value is filtered under a sensitive key and scrubbed
otherwise, then fills the message template from those values: `{Email}` shows `[Filtered]`, and `{{`
and `}}` are braces. An alignment applies to every value, and a format only to an `int`, `long` or
`double`, which the rules leave as numbers; any other value fills in as its scrubbed text. The
template's own text gets the value rules first, since one built by interpolation carries its values as
text. The scrubbed values stay on the record to search by. The message the logger would format is
never exported; a line logged without a template ships its text through the value rules. An exception ships as `exception.type`, `exception.message`
and `exception.stacktrace`, each through the value rules. A line whose scrub throws is dropped, and the
rest of the batch goes on.

**No scope leaves**, since the exporter cannot rewrite one, even where
`Logging:OpenTelemetry:IncludeScopes` asks for them. A line carries its request's trace and span id
instead of `RequestId`.

**The exporter uses SDK internals, resolved by reflection as a host with a DSN builds**, so an SDK
without them stops that host rather than the export thread. A host without a DSN never builds the
exporter, so `SentryLogExportTests`, which inject one, are what catch a missing member in CI. The batch reuses a pooled record once it moves past
it, so the exporter scrubs the SDK's own copy, `LogRecord.Copy`. And the sealed `OtlpLogExporter` reads
its resource, `service.name` with it, from a parent the SDK sets only on the wrapper, which hands its
own on through the internal setter; Sentry shows it as `resource.service.name`. Each line also carries
`sentry.environment` and `sentry.release`, as a span does.

**Free text under a key no rule names gets the value rules only**: `{ErrorMessage}`, `{Url}`,
`{Path}`, and the development mail stub's `{Subject}`. An address or a name in them ships. Postgres
error text under `{DbMessage}` and `{Hint}` is personal, so only an error event's own fields keep it.
The stub's `{Html}` carries the one-time code, so `html` is an `always` key. Sentry's server-side scrubbing is no second net for attributes:
measured, it left an email in a log attribute as sent, though it filters a value containing `auth` and
a key containing `password`. An id under a key no rule names, such as `{PersonId}`, ships;
`{AuthUserId}` falls to the `auth` key pattern.

**One line carries an address on purpose** (R7). A failed Raadtilbolig address call logs
`Raadtilbolig refused an address {Operation} call {Kind} {Status} {Issues} for {QueryOrSlug}` at
`Error`, with the query or slug the call is for as `QueryOrSlug`: the typed query, untrimmed, for a
search, and the slug for a property lookup. It is what the caller passed, so a `not_configured` call or
one whose token fetch failed logs it too, though nothing reached Raadtilbolig. Only that value
recreates a failed call. Every failure kind writes the line, except a call its caller cancels: the
onboarding calculation's facts lookup has its own 10 s deadline, which starts before the transport's,
so a stalled lookup writes only `Calculation queued for HubSpot with incomplete property facts timeout unknown`
([the warning](../../hubspot-upload.md#the-incomplete-facts-warning)).

No key rule matches `QueryOrSlug` and no value rule recognises an address, so Sentry receives the value
as passed: `SentryLogExportTests` pins a typed query with Danish letters, digits and spaces, and a
slug. The key avoids `address`, which the key pattern would filter. The
value rules still apply: a query with `&` glued to the next character, as in `4&6`, loses what follows
to the query value rule, and the line's breadcrumb loses the rest of the line from the `&`, which is
why the value comes last. A CPR number typed into the search box arrives in Sentry as `[Filtered]`,
but Log Analytics stores the console JSON, which nothing scrubs, so it keeps the number as typed for 30
days. A call that answers writes no failure line, though an answer with a provider `error` still
writes the `ProviderErrorCode` warning. Its span keeps the path template, and the line is never an
Issue. Sentry and Log Analytics keep log lines 30 days (`logAnalyticsRetentionInDays` in
`bicep/main.bicep`). On an Issue raised later in the same request, the line is also a breadcrumb that
carries the value ([what an error event may keep](pii-scrubber.md#what-an-error-event-may-keep)), which
`AddressTelemetryTests` pins on the enrich Issue.

`SentryLogExportTests` drives this through the API's pipeline to an OTLP receiver on a loopback socket,
and `EntraMailRouterLogExportTests` finds the router's lines under its own `service.name`.
