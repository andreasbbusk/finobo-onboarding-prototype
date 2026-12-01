# The PII scrubber

## The PII scrubber is the load-bearing part

GDPR: this is Danish consumer-credit data. `SentryPiiScrubber` serializes the outgoing
payload with the SDK's own writer, walks it as JSON, and reads it back through the
SDK's own reader, so the redaction stays generic over the whole payload. The obvious
alternative — mutating the typed `SentryEvent` section by section — **cannot** reach
breadcrumbs at all, because that collection is append-only, and would silently miss
any section a future SDK version adds. If the walk throws, the payload is **dropped**,
not sent.

Sentry's own server-side default scrubbing runs after this, and a `[Filtered]` whole value is
sometimes its doing, not ours. Before 2026-11-25 that was how Graph's message on `cause`,
`graphMessage`, `GraphMessage` and `Reason` was lost; those keys are now Safe Fields, listed in
[traces](traces.md#outgoing-calls).

### What an error event may keep

An error event exists to debug a failure, and that takes the data that caused it. So an error
event's own fields keep personal data: an email, a `+45` phone number, an address, a name, money
figures such as income, debt and a property's value, a case id, a message's recipient, and
Postgres error text, `DETAIL:` and `Failing row contains (…)` alike. That covers the exception's
message and values, `request` with its URL and query values, `user`, `contexts`, `extra` and
`tags`. Sentry keeps an error event for 90 days. Credentials, CPR numbers and client IPs never ship,
in any context, wherever the `always` tier recognises them: a CPR number, a one-time code, a
password, a token, an API key or another secret in `key=value` prose, a `Bearer` token, the
`Authorization` header, cookies, and a client IP under a key. A CPR number inside a failing row is
filtered on the event too. The forms the tier misses are under the known limits below; one is an
IP in free text, which no value rule recognises. Breadcrumbs, spans and logs carry no personal
data, and the breadcrumbs on an error event count as breadcrumbs, with one exception: a failed
Raadtilbolig address call logs the query or slug the call is for ([logs](logs.md)). The line is also
a breadcrumb, where no rule recognises an address, so any Issue raised later in the same request
carries the value. Examples are the enrich Issue, which also names the slug under `slug`, the search
502 for a failure that is not an outage, and the Issue enrich raises when it cannot read the bank
list. A search's breadcrumb reads
`Raadtilbolig refused an address Search call not_configured (null) (null) for Ærøvej 4, 2. th, 5000 Odense C`,
and `AddressTelemetryTests` pins the lookup's on the enrich Issue.

So every rule in `pii-redaction.json` has a tier, `always` or `personal`, and the caller names the
context. `PiiRedaction.ScrubErrorEvent` takes an error event: the root's `breadcrumbs` member gets
every rule, and every other member only the `always` tier. `PiiRedaction.Scrub` applies every rule
to a whole payload, the walk a breadcrumb gets, and `pii-redaction.cases.json` pins its output as
`expected`. `SentryPiiScrubber` uses `ScrubErrorEvent` as `BeforeSend`. Inside, the two contexts are
`RedactionContext.ErrorEvent` and `RedactionContext.OutsideErrorEvent`. The hook runs on the
capturing thread; measured, a 100-breadcrumb event took 3.6 ms.

**The rules are data**, in [`apps/api/pii-redaction.json`](../../../../../apps/api/pii-redaction.json).
The file sits in `apps/api`, the API image's Docker context. `FinoboPlatform.Infrastructure` embeds
it, so every host that scrubs carries the same file, and a build without it fails.
`PlatformSentryOptions` loads it while the host configures Sentry and compiles each regex once. A
malformed file stops the host there: bad JSON, a missing, misspelt, mis-cased or duplicated field,
an empty list, a tier other than exactly `always` or `personal`, an exact or query key not written
normalized, a key pattern with a literal upper-case letter, `_` or `-` outside a character class or
escape, a flag other than a single `s`, or an invalid pattern. Loaded on the first event instead,
the failure would only drop every event, since the scrubber drops what it cannot scrub.
`PiiRedaction` refuses to scrub before `EnsureRulesLoaded` has run, so a host that skips the startup
load drops every payload, which the pipeline tests would show.

| Field | Holds |
| ----- | ----- |
| `keys.exact` | `always` and `personal` lists of keys matched whole, written normalized |
| `keys.queries` | keys, written normalized, whose string is a query string ([query values](#query-values)) |
| `keys.patterns` | `always` and `personal` lists of regexes matched anywhere in the normalized key, which holds only `a-z` and `0-9`, so they take no flags |
| `values` | the string rules, applied to every string: a `tier`, a `pattern`, its `flags` and its `replacement` |

**The web reads the same file through `packages/pii-redaction`**, which bundles it at build time.
Its `scrubErrorEvent` and `scrub` are `PiiRedaction.ScrubErrorEvent` and `PiiRedaction.Scrub`, and
the web's Sentry hooks use them as `beforeSend` and `beforeSendTransaction`. A payload it cannot
redact is dropped, and so is every payload when the rules do not load, as in Safari before 16.4,
which cannot compile a lookbehind. Of the SDK's `sdkProcessingMetadata`, only the sampling context
ships, as the envelope's trace header, so the hooks scrub it with every rule, even on an error
event, and keep its `public_key`, which a key rule would otherwise filter. They leave the rest
alone, since the Node SDK's holds a cycle. The web server captures no incoming request body: a
server function's body is seroval JSON, whose keys sit apart from their values, so no key rule
could judge it. A GET server function carries that JSON in its URL as `?payload=`, so the `always`
tier filters its value in every context: `payload` is an `always` key, which a query string's
parameter name is judged by, and in any other string, such as `request.url`, a value rule takes
what follows `?payload=`, `&payload=` or `&amp;payload=`, in any case, up to the next `&`, `#` or
line end, spaces included. The package's Vitest suite runs `pii-redaction.cases.json`, which is what
keeps the two readers in agreement. So a pattern avoids what .NET and JavaScript read differently:
`\s`, `\w`, `\d`, `\b`, `.` without the `s` flag, `$`, a capturing group inside a repeat, a class
range across the surrogates, a pattern that can match nothing, named groups and backreferences.
JavaScript has no match timeout, so the `longInputs` cases are the web's only guard against a slow rule.

The order of `values` is part of the rules. The `always` tier runs first, then, outside an error
event, the `personal` tier, each in file order. So a personal match cannot swallow a secret first:
`a@b.dk.token=abc` loses its token before the email rule could take `.token` as a label. Within the
personal tier, email runs first, so `user+4512345678@example.com` goes whole instead of losing only
its digits to the phone rule, and phone runs before `email` and `phone` in prose, which would
otherwise take only the `+45` of `phone: +45 12 34 56 78` and leave the digits. Secrets in prose
are two rules, the `always` keywords and the `personal` ones, so
`phone: +45 12 34 56 78;code: 123456` loses its code on an error event while keeping the number.

### Query values

A string under a key in `keys.queries`, which is `request.query_string` on every event,
`http.query` on the web's spans, which carries no leading `?`, and `url.query` on the API's and the
router's, which does, goes through `PiiRedactionRules.ScrubQuery`, the one function for a query
string. It keeps
a leading `?` and splits the rest on `&` only, so `;` is text, and scrubs each part's name up to
the first `=` as text. The name is judged as it ships, decoded: on an error event
`?to%6Ben=abc` is a `token`, and a name still encoded after two decodes is filtered whole, value
and all. Outside an error event every value becomes `[Filtered]`: a part with no `=`
is all value, and an empty part stays empty. So `?query=Testvej%2042&page=2` ships in a
span as `?query=[Filtered]&page=[Filtered]`, `?Vestergade%2012` as `?[Filtered]` and
`?a=1;b=x` as `?a=[Filtered]`, since the address search's typed address matches no value rule. On
an error event a value under an `always` key such as `token` becomes `[Filtered]`, and every other
name, value and part is scrubbed as text: `?query=Testvej%2042&token=abc` ships there as
`?query=Testvej 42&token=[Filtered]`. Anything but a string or null under such a key becomes
`[Filtered]` in either context.

Outside an error event's own fields, the last value rule filters query values in every other
string: after a `?` or `&`, the value after a `name=`, or the whole segment where there is no `=`,
up to the next `&`, `#` or line end. It starts no match where the next character is whitespace or
one of `> ) ] , ' " ? . | : ;`, or where the `&` opens an HTML entity other than `&amp;`, so
`Task<decimal?>`, `x ?? y`, `a?.b?.c` and `&quot;` stay, while `?$filter=` and `&page=` lose their
values and `R&D budget 2026` becomes `R&[Filtered]`, the rest of the line with it. So the request
line a breadcrumb carries and the URL in an `http` breadcrumb lose their query values too.
`SentryPipelineTests` sends a query holding an address, a token and an email through the pipeline
and reads the error event.

**Percent-encoded text is scrubbed decoded as well, in both contexts.** A query string arrives
as the client sent it, so `p=%2B4512345678` would hide the number from every rule. `ScrubString`
applies the rules, then, while the text holds an escape, decodes it and applies them again,
decoding at most twice. A string still holding an escape after that becomes `[Filtered]` whole,
since it could hide a value encoded once more, and loses everything else in it too, such as the
rest of an exception message that quotes a URL encoded three times. The rules also run before the
first decode, so a decoded `%20` or `%26` cannot end a secret's value early:
`password=a%26b` becomes `password=[Filtered]`. What ships is the decoded text, so
`/x/%2B4512345678` arrives as `/x/[Filtered]`. The decode reads text this way:

- An escape is `%` and two ASCII hex digits, in either case. Anything else, such as a bare `%`,
  `%G1` or a `%4` at the end, is plain text and stays.
- `+` stays `+`. It is not read as a space, so `p=+4512345678` is still a phone number.
- Each run of adjacent escapes is one UTF-8 byte sequence, and each invalid part of it becomes
  U+FFFD, as `Encoding.UTF8.GetString` decodes it: a lone `%C3` becomes one U+FFFD, and
  `%ED%A0%80`, an encoded surrogate, becomes three. A leading `%EF%BB%BF` stays, as U+FEFF.

Decoding also changes text that was never URL-encoded, always toward a U+FFFD or a filter:
`LIKE '%ab%'` ships as `LIKE '�%'`, `50%AE` as `50�`, `q=a%26b%3Dc` as `q=a&b=[Filtered]` outside an
error event and `q=a&b=c` on one, and a return URL nested three deep becomes `[Filtered]` whole.

A new or changed pattern, in either tier, adds a case with its output in both contexts and a
long-input case to `pii-redaction.cases.json` in the same PR: the cases pin the scrubber's output,
and the long input shows the rule runs in linear time.

`flags` holds only `s`, at most once, which .NET reads as `Singleline`; the loader adds
`CultureInvariant` and `Compiled`. There is no `i`: the keywords spell each letter's cases out, as
in `[Tt][Oo][Kk\u212A][Ee][Nn]`, with `ſ` beside `s` and the Kelvin sign beside `k`, so `toKen=`
and `paſſword=` are filtered. `password`, `passwd`, `pwd`, `token`, `secret`, and `api_key`,
`secret_key`, `private_key` and `access_key` with or without their `_` or `-`, take no word edge,
so a name ending in one is filtered too, as `accessToken=`, `{"newPassword":` and `ſpassword=` are,
while `tokens=`, `secretary:` and `privateKeyPath=` stay. The word edge before the other keywords
counts both as letters, so `ſotp=` is left alone, as `xotp=` is. `emaİl=` is no keyword.

The patterns spell their classes out, `[0-9]`, `[A-Za-z]`, and `(?<![A-Za-z0-9_])` and
`(?![A-Za-z0-9_])` as the word edges, so `æ` counts as no letter. Whitespace between a key and its
value, after `DETAIL:` and inside a phone number is a written-out class that includes U+0085 and
U+FEFF, while an unquoted value runs until whitespace other than those two, or `&`.

No load-time check proves a rule fast. A repeat inside a repeat, such as `(?:a+)+`, two varying
repeats in a row, such as `[a-z]*[a-z]*`, and an ambiguous alternation in a repeat, such as
`(?:a|aa)*`, can backtrack without end. So every rule starts at a literal or a lookbehind that rules
out most positions, as the email rule's does. Each rule has a one-second match timeout as a
backstop: a timeout throws, and the scrubber drops the payload. Beside it, `longInputs` in the cases
file gives every rule a long adversarial input that `PiiRedactionTests` must scrub within a time
budget a quadratic rule cannot meet.

The rules have known limits; each output below is the one outside an error event, where every
rule applies, unless it says otherwise.

The `always` tier misses these forms of a secret, a CPR number or an IP, in every context:

- A secret after a word that is no prose keyword: `auth=`, `session=`, `jwt=`, `credential=` and
  `Basic` credentials pass, though the key rules filter the same words as keys. `Basic` credentials
  after `Authorization:` or `Authorization=` are filtered.
- `_` before a bare `code` still ends the keyword, so that `status_code=` and `error_code=` survive.
  A one-time code is caught under the names this codebase uses, `verification_code`, `otp_code`,
  `sms_code`, `auth_code`, `mfa_code`, `login_code`, `confirmation_code`, `reset_code` and
  `one_time_code`, also after a camelCase prefix, as in `emailVerificationCode=`, and ships under
  any other, such as `security_code=`, `oauth_code=` or `OAuthCode=`. `presetCode=` stays.
- Matches cannot overlap, so a keyword can swallow the next key as its value: a non-ASCII letter
  glued before `cpr` lets `øcpr=passwd\t=hunter2` keep `\t=hunter2`, and `password: token: abc`
  keeps `abc`.
- A quoted secret or cookie runs to the first quote no backslash escapes, so `token="a\"b c"` goes
  whole, and where none follows it ends at the first quote, so `password="my secret\" next` keeps
  ` next`. A value in escaped JSON runs to the next `\"`, so `{\"newPassword\":\"hunter 2\"}`
  goes whole. An unclosed quote is read as the start of an unquoted value.
- In escaped JSON, an escaped quote inside the value ends it, so `{\"token\":\"a\\\"b c\"}`
  keeps `b c\"}`.
- A decoded `payload` value ends at its first `&`, so `?payload={"s":"a & b"}` keeps `& b"}`. The
  encoded form a server function sends is filtered whole.
- `Authorization:` with no scheme or with `Digest`, and `&amp;amp;payload=`, match no rule, so their
  values ship.
- A CPR number written with a space, `010190 1234`, matches no rule.
- No value rule recognises an IP, so one in free text ships; only the key rules catch an IP.
- The walk scrubs strings and judges keys, but never rewrites a key or a number:
  `{"user@example.com": 1}` in a breadcrumb ships its key, and a CPR number held as a number would
  ship too. Neither has a source today.

The `personal` tier misses these, outside an error event:

- A value can swallow a following `Failing row contains (` or `DETAIL:` marker in contrived input,
  such as `token=abc,DETAIL: secret`, so that rule no longer finds it. `code` after a space is a
  keyword, so `Status code: 500`, `exit code: 1` and Node's `{ code: 'ECONNREFUSED' }` lose their
  value.
- An address run holding two `@` with no whitespace can swallow a phone number or marker glued
  before it: `+45 12 34 56 78test@localhost@x.dk` keeps `+45 12 34 56`.
- The `always` tier runs first, so its match can split a personal value: `paſſword:+45 1234 5678`
  keeps `1234 5678`, and a CPR number inside an address leaves the rest of it,
  `user.0101901234@example.com` becoming `user.[Filtered]@example.com`.
- The email rule reads `%XX` escapes and `%40` as part of an address, so an address encoded once
  goes whole. One encoded twice can still lose its start, because a match made before a decode is
  final: `user+4512345678%2540example.com` becomes `user[Filtered]@example.com`.
- JSON inside a string is prose only for the keywords: in `{"firstname":"X","token":"abc"}` the
  token goes and the name stays.

The phone rule reads only `+45` and eight digits as the web sends them. It misses
`(+45) 12 34 56 78`, `0045 12 34 56 78`, `+45.12.34.56.78`, a double space, and
`p=%2B45+12+34+56+78`, a spaced number in a form-encoded query, since `+` is not read as a
space. A caller that builds such a number and calls the API directly is not provided for. Reading
`+` as `+` also leaves other form-encoded text as it is: `token+=+abc`, `code+:+123456`,
`DETAIL:+secret` and `Failing+row+contains+(secret,+3600)` pass every rule, in every context. A
query string is split on `&` instead, so this matters only for form-encoded text quoted somewhere
else, such as in an exception message. A query parameter's name ships, so data a caller puts
before an `=` ships as well, unless a rule matches it.

An address or a contact id in a URL path matches no rule; an email or a phone number there is
caught once decoded. The SDK's `http` breadcrumb carries an outgoing call's full URL,
decoded, so a client whose paths carry an address or a contact id drops Sentry's handler and its
factory loggers: HubSpot's, whose paths carry a contact id, and Raadtilbolig's, whose
`/v3/autocomplete/{query}` carries the typed address and `/v3/bolig/{slug}` the address as a
slug, such as `testvej-42-2100-kobenhavn-o`. Both use `HttpClientTelemetry.KeepUrlsOutOfTelemetry`,
and `SentryPipelineTests` checks that the Raadtilbolig client has neither while its token client
keeps both. Removing handlers keeps nothing out of a trace, since OpenTelemetry records every call
whatever its handlers, so their spans show a path template instead ([outgoing calls](traces.md#outgoing-calls)).

Everything below becomes `[Filtered]` where its tier applies: `always` everywhere, `personal`
outside an error event's own fields. Keys are normalized first: the Kelvin sign becomes `k` and
`ſ` becomes `s`, everything but ASCII letters and digits is stripped, then the rest is lower-cased,
so `firstName`, `first_name` and `First-Name` are one target. Stripping comes before lower-casing,
so only ASCII is lower-cased. The Kelvin sign is the one character .NET lower-cases to ASCII, and
the prose rules read `ſ` as `s`, so mapping both first keeps `toKen` and `ſecret` filtered as keys,
as `toKen=` and `ſecret=` are in prose.
`tokİen` and `pass²word` are filtered, while `EMAİL` becomes `emal` and passes. Keys that reach
the scrubber are ASCII in practice.

| Rule | Tier | Targets |
| ---- | ---- | ------- |
| Exact key | both | every key in `keys.exact`. `always`: `code`, `codehash`, `pin`, `body` and `html` because an SMS body and a mail's HTML hold the code, and `payload` for a server function's input. `personal`: names, addresses and an address's `slug`, money, `caseid`, `to`, `recipient`, `detail` for Postgres `Exception.Data`, and `dbmessage` and `hint` for Postgres error text. `code` is exact so `statusCode` and `errorCode` survive |
| Key substring | both | every pattern in `keys.patterns`. `always`: credentials, sessions, cookies, `cpr`, `otp` not after `o` (so `rootPath` and `footprint` pass), `key$`, the one-time code names `onetimecode`, `verificationcode`, `smscode`, `mfacode`, `logincode`, `confirmationcode` and `resetcode`, and the client IP: `ip` or `ips` at the end and `ipaddr` anywhere, except after `z` or `sh` (so `zip`, `membership` and `shipAddress` pass), `ipv4` and `ipv6`, `forwarded`, and `addr` or `address` at the end after `client`, `peer`, `source`, `external` or `remote`, for `X-Envoy-External-Address` and `REMOTE_ADDR`. Over-matching an IP key is harmless, and missing one leaks, so the pattern also filters ordinary keys ending in `ip` or `ips`, such as `tooltip`, `tips`, `chips`, `hips` and `skip`, everywhere. `personal`: `email`, `phone`, `mobile`, and `address` in every key but one that normalizes to exactly `serveraddress`, so a span's `server.address` names its host while `server.address.street` and `mailServerAddress` are filtered. `auth` over-matches on purpose |
| Query key | both | [query values](#query-values) in the string under a key in `keys.queries` |
| Bearer or Basic token in any string | always | `Bearer`, or `Basic` after `Authorization:` or `Authorization=`, then whitespace and eight or more token characters |
| Secrets in prose | both | `always`: `password`, `passwd`, `pwd`, `token`, `secret`, and a key (`api_key`, `secret_key`, `private_key`, `access_key`, each with or without `_` or `-`), after anything, so `accessToken=` and `access_token=` count; a one-time code's name (`one_time_code`, `onetimecode`, `verification_code`, `sms_code`, `otp_code`, `auth_code`, `mfa_code`, `login_code`, `confirmation_code`, `reset_code`, with or without `_` or `-`), `otp` or `cpr`, after anything but a letter or digit, and a one-time code's name also after a camelCase prefix, so `emailVerificationCode=` counts; and `code`, after anything but a letter, digit or `_`. `cookie` or `cookies`, whose unquoted value runs to the line end, a single quote or `&`, taking a double-quoted run on the same line whole, so `Cookie: session="…"; theme=dark` goes whole. `personal`: `email` or `phone`. Each followed by an optional quote, escaped or not, `=` or `:`, then a value. For a secret or a cookie, a quoted value runs to the first quote no backslash escapes, or to the first quote where none follows, and for a secret a value in escaped JSON runs from `\"` to the next `\"`. For `email` and `phone`, a quoted value runs to the first quote. An unquoted secret, email or phone runs up to the next whitespace other than U+0085 and U+FEFF, or `&`. For `email` and `phone`, in any string, a value that is only a parameter, `@` then a letter or `_` (`@p0`), or a qualified name ending in `email` or `phone` (`excluded.email`) stays when it stands alone: after it, and after any `)`, comes the end of the string, whitespace other than U+0085 and U+FEFF, or a `,` and such whitespace. So `set email = excluded.email,` keeps its operand before a space or line break, and `phone=@p0,12345678` loses it |
| Email in any string | personal | from the start of a run of address characters, `%XX` escapes among them, through `@` or `%40` and a domain with an alphabetic last label of two or more, so a run holding two addresses, such as `one@example.com+two@example.org`, goes whole |
| CPR in any string | always | `ddMMyy` plus four digits, dash optional, date-validated so epoch timestamps pass |
| Danish phone in any string | personal | `+45` and eight digits, with at most one whitespace character or `-` after `+45` and between digits, so `+4512345678`, `+45 12 34 56 78` and `+45-12-34-56-78` go. A bare eight-digit number stays, and the other forms are a known limit |
| Postgres failing row in any string | personal | from `Failing row contains (` through the end of that string, including newlines. Postgres type output is unescaped, so a tuple parser leaks later columns or misses the match. Npgsql copies `Detail` onto `PostgresException.Message` under `exception.value`, which is not a `detail` key |
| Postgres `DETAIL:` in any string | personal | from `DETAIL:` through the end of that string, because Npgsql labels the field `DETAIL:` in English even where Postgres localizes the value |
| Query value in any string | personal | [query values](#query-values) after `?` or `&` |
| Depth | both | anything nested deeper than 20 levels, so a deep payload is truncated instead of dropped |

The email rule starts a match only at the start of a run of address characters, never inside an
escape, so a long run is tried once rather than from every position in it.

Not matched, because filtering it costs an Issue its usefulness: bare `name` (it is
`contexts.os.name` and `runtime.name` on every event), `statusCode` / `errorCode`,
`keyword`, `userId`, `id`, `url`, `method`, `message`, `trace_id`, `span_id`,
`event_id`, `timestamp`, `filename`, `transaction`, the release string, and
`details` (plural — the error-envelope field, not Postgres `Detail`).

**Request headers ship on error events.** With `SendDefaultPii`
off, the SDK leaves out the connection address and `Cookie` and filters `Authorization`
itself, but sends the other request headers, so the key rules are what stop the client IP and the
proxy secret, and neither ships anywhere. `x-finobo-client-ip`, `X-Real-IP`, `True-Client-IP`,
`CF-Connecting-IP` and the like fall to the IP pattern, `X-Forwarded-For` and `Forwarded` to
`forwarded`, `X-Envoy-External-Address` to the address pattern, and `x-finobo-proxy-secret` to
`secret`. `SentryPipelineTests` sends all five through the pipeline and
reads the error event. A
request span takes `User-Agent` as `user_agent.original`, scrubbed like any attribute, and `Host` as
`server.port` and `server.address`, which the `address` key pattern exempts, so a span names its host.
From our web only, an API span also takes its parent from `sentry-trace` and
`sentry.client_sample_rate` from `baggage` ([traces](traces.md)). No other header reaches it, and a
router span takes neither.

Some things about the walk are not obvious.

- **The JSON reader's depth limit has to be raised.** `JsonDocument`'s default is 64
  and `Utf8JsonWriter` will emit up to 1000, so at the default a payload the SDK could
  write would be dropped by the reader before the walk got the chance to truncate it
  at its own limit of 20.
- **The email pattern requires an alphabetic last label.** Without that,
  `FinoboPlatform.Api@1.0.0+<sha>` reads as an email address — and that is the .NET
  SDK's default `release`, which would then arrive as `[Filtered]+<sha>`. The release
  is what an Issue is grouped and versioned by.
- **`MinimumEventLevel` is `None`.** Left at its default, every `ILogger.LogError`
  becomes an Issue, so an unhandled exception would arrive twice — once from the
  middleware and once from the log line `PlatformExceptionHandler` writes about it.
- **The Raadtilbolig rates fallback is no Issue.** It is a `Warning` log line, and `MinimumEventLevel`
  is `None`, so it reaches Sentry only as a breadcrumb on a later event. The calculation still
  answers 200, so there is no failure to capture.
- **A property answer with data missing is no Issue either.** When `/v3/bolig` answers with an
  `error`, as it does while Tinglysning is down, `RaadtilboligClient` logs one `Warning` with the code
  alone, and enrich answers 200 with the facts. No alert matches it: there is no error issue, no 5xx
  and no failed call ([the address module](../../../modules/address.md#when-the-provider-has-no-answer)).
- **`EnableLogs` is off.** `SentryLog` exposes no way to enumerate an event's
  attributes (`Attributes` is internal, there is no `FromJson`), so the generic
  redaction walk cannot reach them. Log lines reach Sentry through OpenTelemetry
  instead, where the exporter rewrites every attribute ([logs](logs.md)).

**The fail-closed branch is only testable because the round trip takes its serializer
as a parameter.** `SentryPiiScrubber.Scrub<T>` is `internal` rather than `private` and
parameterised on the serializer so a test can inject a throwing one. The SDK's own
writer cannot be made to throw a catchable exception: invalid numbers and a throwing
property getter do not, and deep nesting overflows the stack inside the writer. So the
failure has to be injected. Making that
method private, or inlining the serializer, silently removes the only coverage the
drop path has.

[`apps/api/pii-redaction.cases.json`](../../../../../apps/api/pii-redaction.cases.json) is the scrubber's
specification: the keys filtered everywhere (`alwaysKeys`), the keys filtered outside an error event
(`personalKeys`), the keys that survive, and payloads with their exact output in both contexts,
`expected` from `Scrub` and `expectedOnErrorEvent` from `ScrubErrorEvent`. Payloads are JSON of any
shape, so the walk is pinned too: a container at depth 20, arrays, null, booleans, a number under a
safe key, a container under a sensitive key and query strings. `longInputs` holds, for every value
rule by its index in `values`, a text repeated to about 100 KB that the rule must scrub in linear
time, the test that stands beside the one-second match timeout. An exact output asserts both halves
— PII gone *and* the surrounding structure intact — because a payload stripped to nothing also
satisfies "does not contain the email". A few cases pin output that is not the one wanted, such as
`ſpassword=hunter2`, `passcode=1234` and each known limit: they pin what the scrubber does today,
not the behaviour wanted. `PiiRedactionTests` runs every case, and `SentryPiiScrubberTests` covers
the round trip through the SDK. A new key goes in `pii-redaction.json` and a case in
`pii-redaction.cases.json`, same change.

## What an event leaves out

Four hooks in `PlatformSentryOptions` cut what an Issue carries down to what someone
reads. None of them is redaction, and they live apart from `SentryPiiScrubber`, which
still runs on every event.

| Hook | What it drops | What it keeps |
| ---- | ------------- | ------------- |
| `SetBeforeBreadcrumb(FrameworkBreadcrumbFilter.Filter)` | a breadcrumb whose category starts with `Microsoft.` or `System.` **and** whose level is below `Warning` | our `FinoboPlatform.*` lines, Polly, the SDK's own `http` crumbs, and any framework `Warning` or `Error` |
| `ReportAssembliesMode = None` | `modules`, the loaded-assembly list (about 180 entries, 8 KB) | — |
| `TagFilters` | the tags `Uri`, `OriginalFormat` and `ConnectionId`, which log scopes copy onto the event | `RequestId`, `ActionName` |
| `RuntimeContextFilter`, an event processor | the contexts `Memory Info`, `ThreadPool Info`, `Dynamic Code`, `Current Culture` | `app`, `device`, `os`, `runtime`, `trace` |

**A client's `http` crumb reaches a request's event even where the client keeps the factory's
loggers**, because Sentry's middleware locks the request's scope, and a log scope then adds to it
rather than pushing one of its own. Under a scope that is not locked, as a plain `PushScope` gives, the
crumb stays on the scope its log scope pushed, and a later event does not carry it.

**Breadcrumbs need their own filter** because the console's category levels do not reach
the SDK's logger provider ([`logging.md`](../logging.md#worth-knowing)). Its only floor is
`MinimumBreadcrumbLevel`, `Information` by default. The rule keeps the request's own
story. Measured on a 502 from a Raadtilbolig outage, 22 crumbs became 9: the incoming
request, the token call's `http` 200, Polly's attempt, retry and final attempt, the
`http` 503, the Raadtilbolig error, the handler's error and the completed request.

**The tag filters are anchored regexes.** A plain string in `TagFilters` is a
case-insensitive substring match, so `"Uri"` also drops a tag named `SecurityLevel`
(measured). With all four hooks, the same 502's event went from 28.7 KB to 16.3 KB.
