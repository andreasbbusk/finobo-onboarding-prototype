# meetings

The meeting link's free times, and a booking of one. The module is permanent: booking is not
specific to onboarding, so it outlives the HubSpot upload that also lands with PLAT-596.

**[The free times](#the-free-times), the consultant list and [the booking](#the-booking) go through Microsoft
Graph** wherever the environment's consultant group is configured, and through [the stub](#the-stub) everywhere
else. HubSpot's Scheduler was removed in PLAT-784. The contract is final. Each booking attempt is
[logged](#the-attempt-log), [the guard](#the-guard) refuses a meeting that overlaps one of the
person's, and [the consultant choice](#the-consultant-choice) picks who the meeting is with. A booking
that succeeds also queues the [self-booking for HubSpot](#the-self-booking-in-hubspot).

| | Guards and [rate limit](../shared/rate-limiting.md#the-policies) | Answers |
| --- | --- | --- |
| `GET /meetings/slots?monthOffset=0..12` | none, `meetingSlots` | 200 `{ timeZone, slots: [{ startsAt, endsAt }] }`, `502 bad_gateway` when Graph or the consultant group fails on a read that misses [the cache](#the-cache), or `500` when [the closed days](#the-closed-days), [our own attempts](#our-own-attempts) or [the consultants' dates](#the-consultants-dates) cannot be read |
| `POST /meetings/book` | the phone-verified proof cookie, `bookMeeting` per verified number | 200 `{ outcome, startsAt, endsAt, consultant }`, or an error below |

Neither takes a session, since booking is offered on the result page before an account exists.
Booking takes the phone-verified proof instead (René, 2026-10-26), and the booking's phone is the
number the proof verified. The email in the body still identifies the person, so a caller with a
proof can book on any address. René accepted that risk for PLAT-596.

How many is bounded per verified number by `bookMeeting`, which counts every request whatever it answers
([rate limiting](../shared/rate-limiting.md#per-account-and-per-proof-limits)).

The same caller can also learn whether another person has a meeting at a time. Their email and an exact
booked start answer `200 already_booked` with the start, the end and the consultant's first name, and a start overlapping one of their
meetings answers `409 conflict`. A guess that misses books a meeting in their name. René accepted this
read alongside the booking risk until the Graph booking, PLAT-728, revisits it (2026-10-30).

Both acceptances rested on HubSpot mailing the person a confirmation, so probing was visible to them.
The Graph booking creates the meeting with no attendee, and [the invitation](#the-invitation) then adds the
person to it, so Exchange mails them.

```mermaid
flowchart TD
    Req(("POST /meetings/book")) --> Proof{"live proof cookie?"}
    Proof -- "no" --> F403["403 forbidden"]
    Proof --> Valid{"body valid, and<br/>marketing consent granted?"}
    Valid -- "no" --> B400["400 bad_request"]
    Valid --> Running{"another attempt by this<br/>person still running?"}
    Running -- "yes" --> P409["409 in_progress, retry later"]
    Running -- "no" --> Gone["the person's booked meetings it overlaps<br/>that Outlook shows cancelled or moved<br/>are cancelled"]
    Gone --> Overlap{"overlaps a meeting the<br/>person has or may have?"}
    Overlap -- "booked at the same start" --> Already(("200 already_booked,<br/>that meeting"))
    Overlap -- "booked at another start" --> C409["409 conflict, pick another time"]
    Overlap -- "unconfirmed" --> C409
    Overlap -- "no" --> Free{"a consultant free at that<br/>time and within their dates?"}
    Free -- "no" --> C409
    Free --> Book["the scheduler books the meeting<br/>with the first one free"]
    Book -- "confirmed" --> Booked(("200 booked"))
    Book -- "refused, nothing booked" --> G502["502 bad_gateway"]
    Book -- "not confirmed" --> N504["504 not_confirmed"]
```

- **`booked` and `already_booked` are both 200 with the same body.** The generated client cannot
  see the status, so `outcome` is what tells them apart. `already_booked` is the person's meeting at
  the requested start, with the end it was booked with.
- **`in_progress` and `not_confirmed` are codes of their own.** `in_progress` asks the caller to
  wait and retry, where `conflict` asks for another time. `not_confirmed` means the meeting may
  or may not exist, unlike `bad_gateway`, where nothing was booked. It is a 5xx, so it reaches
  Sentry.
- **A retry after `not_confirmed` answers `409 conflict`** for every time that overlaps the
  unconfirmed one, since that meeting may exist and nothing settles it later. A time that does not
  overlap it books.
- **The web's transport gives up after 20 seconds** (`REQUEST_TIMEOUT_MS`). The answer waits only on the Graph
  deadlines, at most 18 seconds, since the queue sends come after it; a database stall is not in that sum
  ([how long a booking can take](#how-long-a-booking-can-take)).
  A caller that leaves does not cut the booking short, since the scheduler sends it on its own token.
- `startsAt` and `endsAt` carry the `Europe/Copenhagen` offset, and `monthOffset` counts months in
  that zone. `MeetingCalendar` in `Core` holds both the zone and the twelve-month window.
- **The endpoints sit on the `IMeetingScheduler` port**, the free times through `MeetingSlotsService`, which
  applies the opening hours, [the closed days](#the-closed-days), [our own attempts](#our-own-attempts) and
  [the consultants' dates](#the-consultants-dates), and the booking through `MeetingsService`, which logs the attempt
  around it. The port also lists the consultants and reads a consultant's photo, for
  [the consultant sync](#the-consultant-table).
  `GraphMeetingScheduler` implements it where both Graph keys are set, and `StubMeetingScheduler` everywhere else.
- **`MeetingsService` reports each attempt's outcome to PostHog**; the events are in [analytics](../shared/telemetry/analytics.md#the-events).

## How long a booking can take

A booking normally answers in about 2 seconds. The rule for every onboarding call is that its deadlines, added up
along its slowest path, stay under the web's 20 seconds, so the customer gets the API's answer, which says what
happened, rather than the web giving up. Each Graph call and queue send of a booking ends at its own deadline, all of
them in `Core/Timeouts.cs`:

| Step | Deadline | A timeout there |
| --- | --- | --- |
| [the recheck](#the-booking) | 6 s, `GraphMeetingBookingRead` | `502 bad_gateway`, nothing booked |
| [the lookup](#a-meeting-cancelled-or-moved-in-outlook) of each booked meeting of the person's that the time overlaps, at most one on the half-hour grid | 6 s each, `GraphMeetingBookingRead` | fail-closed: the meeting still refuses the time, or answers `already_booked` |
| [the meeting's creation](#the-booking) | 6 s, `GraphMeetingCreate` | `504 not_confirmed`, the row `unknown` |
| [the invitation](#the-invitation)'s and [the self-booking](#the-self-booking-in-hubspot)'s queue sends, side by side and after the answer | 5 s, `MeetingInvitationSend` and `HubSpotUploadSend` | nothing the customer sees, and a Sentry issue with the booking's id for each send |

"Graph slow" below is every Graph call answering just inside its deadline, and "Service Bus down" is every send
running to its 5 seconds, with Graph at its normal 2 seconds or so. The sends come after the answer, so Service Bus
adds nothing to it. Kestrel serves HTTP/1.1 requests one at a time per connection and reads the next only after the
completion callbacks finish, and the ingress reuses that connection, so a slow send (up to 5 s when Service Bus is down)
can delay whichever request comes next on the same connection, from any caller.

| The answer | Graph slow | Service Bus down | Both |
| --- | --- | --- | --- |
| `booked` | 6 + 6 = 12 s | 2 s | 12 s |
| `booked`, after a lookup that shows the person's overlapping meeting cancelled or moved | 6 + 6 + 6 = 18 s | 2 s | 18 s |
| `already_booked` | 6 + 6 = 12 s | 2 s | 12 s |
| an error, which sends nothing | 6 + 6 + 6 = 18 s at most | 2 s | 18 s at most |

These sums are the Graph deadlines only (the sends come after the answer); a database stall is not in them. No
database step has a deadline of ours: a step can run several commands, each bounded only by Npgsql's default of 30
seconds, and opening a connection by its default of 15. The steps are the start, the read of the closed days and of the
consultants' dates, the read of the person's overlapping meetings and the cancel of each one Outlook shows gone, the
reservation with its wait behind [the advisory lock](#the-consultant-choice), the settle, and the consultant's row.

- **The booking's two reads have 6 seconds of their own.** `GET /meetings/slots` and the consultant sync keep
  `GraphMeetingRead`'s 8, since the slots' read has been measured at up to 7.1 seconds. The creation keeps its 6:
  a timeout there leaves an `unknown` row that holds the time and the consultant.
- **The two sends run after the answer, side by side, still inside the request.** `MeetingsService` hands them over
  as one task, and the endpoint runs it in the response's `OnCompleted`, so the customer has the answer before
  Service Bus is waited on. Kestrel ends a request only after its completion callbacks, so a deploy's graceful
  shutdown waits for them as for the request, up to the host's default 30-second `ShutdownTimeout`, and it runs them
  for a caller who has left too. Measured on Kestrel under .NET 10 (2026-11-19): with a 3-second callback, the client
  had the whole response after 0.1 seconds and SIGTERM took 3.0 seconds to end the process, while a `Task.Run` started
  at the same point was dropped 17 milliseconds after SIGTERM.
- **There is no outbox.** A send that fails or times out is reported, with the booking's id, and lost.
- **The request's own duration still counts the sends**, in its trace but not in its `request completed` log line, which
  `RequestLoggingMiddleware` writes before them.

## The attempt log

Every booking request that passes validation leaves one row in `platform.meeting_booking`, the stub's
included. `MeetingsService` reads and writes it around the call to the scheduler, each step in a short transaction of
its own, so none is held while the scheduler or a calendar answers.

- **Before the scheduler is asked**, the attempt is inserted as `pending`, with a 60-second lease
  (`MeetingsService.Lease`). Once the scheduler gives the meeting's length, [the guard](#the-guard)
  stores the requested end in `ends_at`, and [the consultant choice](#the-consultant-choice) stores the
  consultant in `consultant_id`. The scheduler books exactly that time, so the settle never moves it
  outside the reservation's lock.
- **Once the scheduler answers**, the row is settled and the lease cleared: `booked`, `rejected` (the
  booking was refused), `failed` (nothing was booked: the booking never left the API, or the caller
  left before it was sent) or `unknown` (the booking was sent and never confirmed). A failed call keeps
  the status it was answered with in `http_status`, never its message, and a `booked` row keeps the Outlook
  event's id in `calendar_event_id`. That is Graph's default id, not its immutable one, because HubSpot's calendar
  sync recognises our meeting only by the default id; a meeting dragged to another calendar gets a new id and reads
  as cancelled. The settle runs even when the caller has left, and a request whose
  caller left still ends as cancelled.
- **A `booked` row becomes `cancelled`** once Outlook shows its meeting cancelled or moved, which is looked up only
  when [the person books over it](#a-meeting-cancelled-or-moved-in-outlook). It keeps its other columns, and holds
  neither the person nor the consultant.
- **No email is stored.** `email_key` is HMAC-SHA256 of the trimmed, lowercased email under the vault
  secret `Meetings--EmailKeySecret` (`Meetings:EmailKeySecret`). A revision that reads a vault does not
  start without it or with one shorter than 32 characters. Any other host without it, or without a
  database, answers every booking `500`, before the scheduler is asked and before the body is validated.
- **A row is kept 30 days** (`MeetingsService.Retention`, `expires_at`), and a `booked` or `unknown`
  row at least through the day of its meeting in Copenhagen, so a meeting further out that may exist
  stays visible until it has happened. The reservation keeps a `pending` row as long as an `unknown`
  one, so a crash before the settle does not shorten it. Each booking first deletes every expired row,
  in the transaction that inserts its own.
- **A database failure on the first write answers `500`** before the scheduler is asked. No failure of the
  settle, not even a bug, changes the answer: it raises a Sentry issue with the exception's type, and
  the row stays `pending`, as a crash would leave it, so [the guard](#the-guard) answers the person
  `409 in_progress` until its lease has run out, and treats it as `unknown` after that. A failure
  other than a database one is also logged with its stack trace, and its message reaches Sentry with
  the issue so it can be debugged, [scrubbed as on every error event](../shared/telemetry/sentry/pii-scrubber.md#what-an-error-event-may-keep).
- **The table is backend-only**: no grant or policy for `authenticated`. A booking has no session and
  can come before the account exists, so the rows are written as the backend and name no person.
- [The guard](#the-guard) reads the rows.

## The guard

A person may hold several meetings, but never two at overlapping times (René, 2026-10-27). There is no
index on the time: [the consultant choice](#the-consultant-choice) keeps a consultant to one meeting at a
time. The requested `[start, start + the meeting's length)` overlaps a row's
`[starts_at, ends_at)` when they meet: 10:00 and 10:15 overlap on a 30-minute meeting, and 10:00 and
10:30 do not.

1. **One attempt in flight per person.** In the transaction that inserts the `pending` row,
   `MeetingBookingRepository.StartAsync` deletes every expired row, turns the person's `pending`
   rows whose lease has run out into `unknown`, and inserts with `on conflict do nothing` under a
   partial unique index on `email_key` where `status = 'pending'`. Of two requests at once, the second
   waits on the first's row, inserts nothing, and is recorded `blocked` and answered `409 in_progress`.
2. **The overlap check, once the scheduler gives the length.** First the person's `booked` rows that overlap are
   [looked up in Outlook](#a-meeting-cancelled-or-moved-in-outlook), and those cancelled or moved are cancelled.
   Then, before the booking is sent, `ReserveAsync`
   locks the attempt's row, stores the requested end on it and reads the person's `booked` and
   `unknown` rows that overlap it, through a plain index on `email_key` (René, 2026-10-30). A check can run beside another for the same person only when a
   stalled attempt's lease was taken over. If the stalled attempt reserved first, the takeover waited
   on its row lock, and the new holder sees its end. If the takeover came first, the stalled row is
   `unknown`, so its own end overlaps it and it is refused.

| The overlapping row | The answer |
| --- | --- |
| `booked` at the same start, still there in Outlook | `200 already_booked` with its stored start, end and consultant |
| `booked` at another start, still there in Outlook | `409 conflict` |
| `unknown` | `409 conflict` |
| none, or only `booked` ones Outlook shows cancelled or moved | [a consultant is chosen](#the-consultant-choice) |

- **Every refusal leaves the attempt's row `blocked`**, and sends no booking.
- **A `booked` row at the same start wins** where several rows overlap, as after the meeting's length grows.
- **Fail-closed on `unknown`.** A timeout or a 5xx may have booked the meeting, and so may an attempt that
  stopped after its reservation. An `unknown` row with no end never reached its reservation, so it sent
  nothing and refuses nothing.
- **`already_booked` is the same booking retried**, so nothing is booked, and the row stays `blocked`. Its
  `consultant` is the one the row holds, answered from [their consultant row](#the-consultants-photo) without
  asking Graph. Its Graph deadlines add up to less than the web's 20 seconds
  ([how long a booking can take](#how-long-a-booking-can-take)).
  The self-booking is queued as for `booked`.
- **A row whose time has passed stays as it is.** Only a time that has passed too could overlap it.

### A meeting cancelled or moved in Outlook

The consultant owns the meeting and can cancel, delete or move it in Outlook, which tells our rows nothing. So when an
attempt overlaps one of the person's `booked` rows, `MeetingsService` asks Graph for that row's event,
`GET /users/{consultant}/events/{calendar_event_id}?$select=start` with the start in UTC, before the reservation:
no calendar is asked inside its transaction or while it holds the lock.

| Graph answers | The row | The attempt |
| --- | --- | --- |
| 404 `ErrorItemNotFound`, as for a meeting its organizer cancelled or deleted | `cancelled` | goes on as if the row were not there |
| 200 with another start, as for a moved meeting | `cancelled` | goes on as if the row were not there |
| 200 with the row's start | stays `booked` | `200 already_booked` or `409 conflict`, as above |
| anything else, a 404 with another code (a mailbox Graph refuses) included, or nothing within its 6 seconds (`Timeouts.GraphMeetingBookingRead`) | stays `booked` | as above, and a Sentry issue |

- **Fail-closed.** A failed lookup leaves the answer as it was: one warning with the 502's cause, which holds
  Graph's statuses, error code and message (no code or message once the resends are spent), and the issue "A
  booked meeting could not be looked up in its consultant's calendar, so it still refuses the person's time" with
  only the cause's type.
- **Only a row with an event is looked up.** The stub's rows have none, so they keep their answer. `unknown` rows are
  never looked up; nothing resolves them yet (PLAT-792).
- **A moved meeting is not followed.** Its row is cancelled, so the guard no longer sees the meeting at its new time,
  and the person can book over it.
- **Nothing is looked up otherwise.** A row nobody books over stays `booked`, and
  [the consultant choice](#the-consultant-choice) says how long it holds its consultant.
- **A failed read of the rows, or a failed cancel, answers `500`**, and the attempt settles `failed`.

## The consultant choice

The scheduler hands the reservation the consultants free at the requested time, best first. In the
transaction of [the guard](#the-guard)'s overlap check, `ReserveAsync` takes `pg_advisory_xact_lock` on one
fixed key, drops every candidate who holds a row overlapping the time, and stores the first one left in
`consultant_id`, their Entra object id. The scheduler then books the meeting with that consultant.

- **A row holds its consultant where Graph may not show its meeting yet**: `unknown`, `pending` once reserved, and
  `booked` when it was settled after, or less than a minute before, [the recheck](#the-booking) began. The minute
  (`ReadMargin`) covers the moment free/busy takes to show a new meeting, and skew between the clocks that stamp the
  settle and the read. An older `booked` row is left to Graph, which shows the meeting, or its cancellation or move.
  A `pending` row past its lease may have sent its booking, so it holds them, fail-closed, until it is resolved or
  deleted. A `rejected`, `failed`, `blocked` or `cancelled` row holds no one.
- **The lock is the only guard against a double booking.** Each reservation waits for the one before it to
  commit, so it reads the consultant that one took. There is no unique index on the consultant and the time.
- **No candidate left answers `409 conflict`**, and the attempt is logged `blocked` with no consultant. A start on
  [a closed day](#the-closed-days) leaves none, since `MeetingsService` hands the reservation no candidate then, and
  it hands it only the candidates [within their dates](#the-consultants-dates) on the start's day.
- **The person's own overlap is checked first**, so a retry of their booked time is `already_booked`, not a
  conflict over the consultant that meeting holds.

### The consultant's photo

A `200` that names its consultant, `booked` or `already_booked`, carries their first name and photo, read in one
query from their [row in the consultant table](#the-consultant-table): `booked` once the attempt is settled, and
`already_booked` once the reservation has found the person's meeting. A booking asks Graph for neither. `photo` is a
data URI of Graph's `GET /users/{id}/photos/96x96/$value`, in the content type Graph answered, which
[the consultant sync](#the-consultant-table) stores.

- **A row that gives nothing never costs a booked meeting its consultant.** `booked` then keeps the consultant the
  reservation chose, with the first name Graph listed and `photo: null`, since
  [the HubSpot write](#the-self-booking-in-hubspot) takes the meeting's owner from it. `already_booked` answers
  `consultant: null`. A row gives nothing where there is none, it has no first name, or it cannot be read.
- **A row that cannot be read never fails the answer**, since the meeting is booked either way. The repository logs a
  database failure, and a caller who has left is no failure. Anything else is a bug: one warning, and the Sentry issue
  "A consultant's row could not be read, so the booking is answered without it" with only the exception's type.
- **A consultant who leaves the group keeps their row**, so a meeting booked with them is still answered with their
  name and the photo stored last.
- **A photo changed in Entra shows from the sync's next run**, a day later at most, or at the next cold start.

## The booking

Where [the Graph keys](#the-free-times) are both set, `GraphMeetingScheduler` books the meeting in the chosen
consultant's Outlook calendar.

1. **The recheck** is one `getSchedule` over every consultant for the requested day's opening hours, read fresh
   and never from a cache, so a meeting a consultant put in Outlook after the free times were read refuses the
   time. A start the free times would never offer (off the grid, outside opening hours, inside the notice or past
   the horizon) reads nothing and has no candidate. A failed recheck, or one still running at its 6 seconds
   (`Timeouts.GraphMeetingBookingRead`), answers `502 bad_gateway` and leaves the row `failed`, since nothing was sent.
2. **The candidates** are the consultants free at the requested time, the one with the most free half hours that
   day first, and those with as many in random order, so no consultant is always the one picked.
   [The consultant choice](#the-consultant-choice) takes the first of them within
   [their dates](#the-consultants-dates) and free in our own rows, and an empty list answers `409 conflict`.
3. **The meeting** is `POST /users/{consultant}/events` at exactly the reserved time, as Danish wall-clock time in
   `Romance Standard Time` (Windows' name for Europe/Copenhagen), so the event, and so the customer's invitation,
   carries the Danish time zone instead of UTC, while the free/busy reads stay in UTC. It has no attendee, `isOnlineMeeting: false`,
   `allowNewTimeProposals: false` and `transactionId` set to the attempt's id. It runs on its own 6-second deadline
   (`Timeouts.GraphMeetingCreate`), not the request's token. On 429, 503 or 504 the SDK resends up to three
   times, waiting Graph's `Retry-After` or its own backoff, until its waits would pass 5 seconds, a second short of
   the deadline. Graph answers a resend under the same `transactionId` with the event the first send created, so
   nothing is booked twice. A 5xx on any send keeps the attempt `unknown` whatever a later send answers, since that
   send may have created the meeting.
   `http_status` holds the last status Graph answered, also where the deadline cut a wait between resends. It
   stays empty where Graph answered nothing, and on a 2xx without the event's id.

| Graph answers in the end | The row | The answer |
| --- | --- | --- |
| 201 with the event's id | `booked`, with `consultant_id` and the event's id in `calendar_event_id` | `200 booked` |
| 400, 403 or 404, or a 429 the SDK stops resending (after the fourth send, or where its next wait would pass the 5 seconds), with no 5xx before it | `rejected`, with `http_status` | `502 bad_gateway` |
| a 5xx on any send, nothing within the deadline, a lost connection, a body the SDK cannot parse, a 2xx without the event's id, or no token for the resend a 401 asking for new claims gets | `unknown`, keeping `consultant_id`, with Graph's last status in `http_status` where it answered one (none on a 2xx without the event's id) | `504 not_confirmed` |
| a 4xx whose body the SDK cannot parse, such as a gateway's HTML 403, since the SDK fails on the body before it refuses with the status | `unknown`, keeping `consultant_id`, with the 4xx in `http_status` | `504 not_confirmed` |
| nothing, since the API's Graph identity got no token, or the consultant's [mailbox queue](#the-mailbox-queue) got no slot within the deadline, before the first send | `failed` | `502 bad_gateway` |

- **A 403 is a mailbox outside the Exchange scope**
  ([the rights](../../../bicep/README.md#the-graph-identity-and-its-calendar-rights)). Like every 502 and 504, it
  reaches Sentry with a cause that holds every status Graph answered, in order, with the last one's error code and
  Graph's message (neither once the resends are spent, since the SDK's text then quotes Graph's raw body, which can
  be a gateway's page), the name of what the SDK could not parse, or the timeout, connection or token failure.
  Graph's message can name the consultant; it is kept because the code alone does not say what failed. A read's
  statuses start with its members call's.
- **A throttled creation ends `rejected`** (`502 bad_gateway`, `http_status` 429), since Graph created nothing, and
  holds no consultant's or customer's time: the SDK stops resending once its waits would pass 5 seconds, which leaves
  the deadline's last second for the last send. The limit counts only the waits, not each send's own time, so a run
  of slow sends can still reach the deadline and end `unknown`. It is not the whole 6 seconds because the SDK still
  waits when its waits add up to exactly the limit.
- **`unknown` is fail-closed**: the meeting may exist, so its consultant stays taken at that time and the person
  gets `409 conflict` on an overlapping one. Nothing resolves it yet (PLAT-792).

### The meeting's text

The subject and body come from `Core/Email/Templates/meeting-invitation.html`, rendered by `MeetingInvitation`
through `EmailTemplate` as a mail is: the `<title>` is the subject, every value is HTML-encoded, and the body is
sent as `contentType: html`. The subject is "Økonomitjek med Finobo / " and the customer's first and last name,
and the body greets them by first name and gives the number they will be called on: the proof's phone, spaced as
`+45 12 34 56 78` by `ContactPhone`, the helper the HubSpot upload writes the phone with. It also gives
Finobo's own phone number and opening hours for questions before the call. The body is Finobo's branded HTML
design, and its logo is a PNG fetched from finobo.dk, so a client that blocks remote images shows the alt text
"finobo" until the reader allows images.

- **The names are cleaned, never refused.** They are free text and the email is unverified, so uncleaned, a caller
  with a proof could put any words in a mail from a consultant's mailbox, which [the invitation](#the-invitation) sends. Only
  letters and the combining marks on them, spaces, hyphens and apostrophes are kept, at most 60 per name, so a
  mark whose letter was dropped goes too. There is no full stop, so a name spells no web address, and no letter or
  mark that draws nothing (Unicode's default-ignorable ones, such as the Hangul fillers and the variation
  selectors, the Egyptian hieroglyph blanks and the Khitan filler), so a name cannot be invisible. A name left
  empty drops out of the subject, which loses its separator only when both names are empty, and an empty first
  name leaves the greeting just "Hej". Refusing the name would answer the booking `400` after the contact step
  accepted it.
- **The name and phone are kept outside our retention.** They sit in the consultant's Outlook calendar, and in
  the customer's inbox once [invited](#the-invitation), where neither the attempt log's expiry nor
  `UnclaimedCasePurge` reaches. HubSpot holds both already.

## The invitation

The meeting is created with no attendee, so the customer is put on it afterwards and Exchange mails them the
invitation from the consultant's mailbox. Once an attempt is settled `booked`, `MeetingsService` hands
`IMeetingInvitations` the attempt's id, the consultant, the event's id and the email in the body, beside
[the self-booking](#the-self-booking-in-hubspot)'s send, once the answer is out
([why](#how-long-a-booking-can-take)).
`already_booked`, `rejected`, `failed`, `unknown` and `blocked` invite no one.

```mermaid
flowchart LR
    Service["MeetingsService<br/>after the answer"] -- "one message, 5 s timeout" --> Queue[("sbq-meeting-invitations")]
    Service -. "send failed or timed out" .-> Sentry["Sentry issue<br/>with the booking's id"]
    Queue --> Processor["MeetingInvitationProcessor"]
    Processor -- "PATCH the event's attendees" --> Graph["Microsoft Graph"]
```

- **The message** is `{ bookingId, consultantId, calendarEventId, email }` with `MessageId` = `bookingId`, so
  the queue's 10-minute duplicate detection drops a resend. The name and phone stay out: the event's subject
  and body hold them already.
- **The send never throws.** `ServiceBusMeetingInvitations` gives it 5 seconds (`Timeouts.MeetingInvitationSend`), and waits no
  longer even while the SDK opens its connection, when it ignores the token. A send that fails or times out is
  lost, though one cut off at 5 seconds may still land: it logs a warning with its Service Bus reason and the booking's id, and raises
  the Sentry issue "A meeting invitation may not have been queued" with both. The booking still answers
  `200 booked`, and the meeting stays in the consultant's calendar with no attendee.
- **The processor** sends `PATCH /users/{consultant}/events/{event}` with the customer as the one `required`
  attendee, through the scheduler's own Graph client, so it waits in [the mailbox queue](#the-mailbox-queue)
  like a booking. It patches without reading first, since a repeated `PATCH` sends no second mail (measured
  during PLAT-728).

| Graph answers | The message |
| --- | --- |
| 2xx | completed |
| 404, as when the consultant deleted the event | dead-lettered `event-not-found` at once, so someone can call the customer |
| 400 | dead-lettered `rejected` at once |
| anything else: 403, 429 or 5xx after the SDK's resends, a lost connection, a token failure | abandoned after waiting 1, 2, 4, 8 or 16 minutes under its lock, the wait the HubSpot upload uses (`Redelivery`), and dead-lettered `retries-exhausted` on its sixth delivery |
| nothing: the message holds no invitation | dead-lettered `unreadable` at once, without calling Graph |

- **Every dead letter raises an issue**, "A meeting invitation was dead-lettered", with the reason, the
  booking's id, Graph's status and Graph's error code only, and the queue's
  `alert-<env>-platform-invitation-dead-letters` fires too, where
  [alerts are enabled](../../../bicep/README.md#which-environments-alert). The dead letter carries the customer's email, so the
  [dead-letter purge](../shared/hubspot-upload.md#purging-dead-letters) deletes it after 30 days.
- **A backoff holds its message.** The processor renews the lock past every wait (`Redelivery.LockRenewal`)
  and runs 16 messages at once, so one invitation waiting out its backoff does not hold up the rest. A stop or a
  lost lock leaves the message unsettled with an information line and no issue, and it is delivered again.
  `Meetings:Invitations:MaxDeliveryCount` is the queue's own `maxDeliveryCount`, passed on by `bicep/api.bicep`,
  and the API does not start without it.
- **A message older than a day** is dead-lettered by the broker once a receiver reaches it, since an invitation
  after the meeting is of no use. With no receiver it stays in the queue and raises no issue, so the processor's
  own errors are issues, and `alert-<env>-platform-invitation-not-draining` fires once the queue has not emptied for
  the alert's window, where [alerts are enabled](../../../bicep/README.md#which-environments-alert).
- **Every line** names the booking's id, the delivery count, Graph's status or error code and the exception's
  type, never the email. A processor error logs its source and Service Bus reason. It raises the issue "Meeting
  invitation processor failed" when a person must clear it: a missing identity or role, a missing or disabled
  queue, or a bug in the handler.
- **It runs only with Graph and a queue.** `AddPlatformMeetingInvitations` registers the sender, the processor
  and the queue's purge where `AddPlatformMeetingsGraph` returned the Graph client and both
  `Meetings:Invitations:ServiceBusNamespace` and `:QueueName` are set (`bicep/api.bicep`; a preview has its own
  `sbq-meeting-invitations-pr<N>`). Its Service Bus client is keyed apart from the upload's and signs in as the
  API identity. Everywhere else `NullMeetingInvitations` logs the booking's id and drops it, so no receiver
  starts locally, in the tests or in the host `dotnet build` starts. The stub's bookings have no event, so they
  invite no one.

### Retrying a dead-lettered invitation by hand

Once the cause is fixed, such as a mailbox brought into the Exchange scope after `retries-exhausted`, a person
re-sends the dead letter from the portal's
[Service Bus Explorer](https://learn.microsoft.com/azure/service-bus-messaging/explorer#resend-a-message):

1. Open the namespace `sbns-<env>-platform-finobo`, then **Queues**, `sbq-meeting-invitations` and **Service Bus
   Explorer**. Under its **Settings**, choose **Microsoft Entra ID** and **Save**: the explorer starts on access
   keys, which the namespace refuses, and the choice is the portal's, so no template can make it.
2. Choose **Peek Mode**, the **DeadLetter** subqueue and **Peek from start**. The dead-letter reason and the
   message id, which is the booking's id, are under **Message Properties**.
3. Select the message, **Re-send selected messages**, then **Send**. The copy goes to the queue and the
   processor patches it as any other. The dead letter stays until the purge, or until it is received in
   **Receive Mode** with **PeekLock** and completed.

- **The roles.** Peeking and receiving need Azure Service Bus Data Receiver, and re-sending needs Data Sender, or
  Data Owner for both ([the explorer's roles](https://learn.microsoft.com/azure/service-bus-messaging/explorer#prerequisites)).
  The human access group holds Data Receiver and Data Sender in every environment, prod included
  ([the access](../../../bicep/README.md#the-hubspot-upload-queue)). The namespace takes no access key, so the
  explorer's key sign-in is no way in.
- **A re-send replaces the event's attendees with the customer**, removing anyone the consultant added since, so
  check the event in Outlook first.
- **A re-send sends no second mail** to a customer who was already invited, since a repeated `PATCH` sends
  none. A re-sent `event-not-found` or `rejected` letter fails the same way again: the event is gone, or Graph
  refuses the same body. Those customers are called instead.
- **Duplicate detection** drops a copy whose message id the queue saw in the last 10 minutes. A letter
  dead-lettered at once is that young, so wait, or give the copy another **Message ID** in the form.

## The free times

Where `Meetings:Graph:ManagedIdentityClientId` and `Meetings:Graph:ConsultantGroupId` are both set,
`GraphMeetingScheduler` reads the consultants and their free/busy from Microsoft Graph and
[books](#the-booking) through it. Without either key, as locally, in the tests and in an environment with no
group id yet, [the stub](#the-stub) answers all three.

| Key | Set by | Holds |
| --- | --- | --- |
| `Meetings:Graph:ManagedIdentityClientId` | `bicep/api.bicep`, from `id-<env>-platform-graph`, only where the group id is set | the API's own Graph identity, which `ManagedIdentityCredential` signs in as. `AZURE_CLIENT_ID` stays the API identity |
| `Meetings:Graph:ConsultantGroupId` | `bicep/api.bicep` | the consultant group's Object ID; staging and a preview use dev's. Empty in an environment until `Grant-MeetingCalendarRights.ps1` has run for it and Exchange's cache (up to 2 hours) has passed |
| `Meetings:Graph:ActivateConsultants` | `bicep/api.bicep`, `true` in dev, its previews and staging only | whether [the consultant sync](#the-consultant-table) fills an empty `active_from` with today; `false` by default |

- **The consultants** are the group's direct members, `GET /groups/{id}/members?$select=id,givenName,surname,mail`,
  minus those without a `mail`. One page and one free/busy call hold the group while it has at most 100
  members with a mail (a 101st gives `ErrorMailboxDataArrayTooBig`). A group that answers with no member with a `mail` answers the same `502 bad_gateway` as a
  Graph failure, with a cause that carries only the member count, so it is logged once by whoever catches it:
  Graph leaves `mail` out without `User.ReadBasic.All`, and an empty calendar would tell no one.
- **The free/busy** is one `getSchedule` over every consultant's address, asked through a consultant's mailbox,
  because Exchange answers 403 through a mailbox outside the calendar scope. It goes through the first member Graph
  lists. A mailbox that refuses with 403 (outside the scope, as until Exchange's cache has caught up with someone who
  just joined the group) or 404 (a `mail` but no Exchange Online mailbox) logs one warning with the status and
  Graph's `message`, and the same call goes through the next member, in Graph's order, within the read's deadline
  (8 seconds, the booking's recheck 6). The refusing member's
  calendar then counts as unanswered, as described below, even where the answer shows them free, because the scope
  that refused the call also refuses a meeting in that mailbox. Nothing remembers a refusal, so a mailbox that keeps
  refusing adds a call to every read that asks Graph. When every mailbox refuses, the read answers 502 with every
  status. A 429, a 5xx, the read's deadline running out or an answer the SDK cannot parse is not tried through the next
  mailbox and answers 502, whether or not a refusal came first. Every read that misses [the cache](#the-cache), and each of
  [the refresh](#the-free-times-refresh)'s, goes through the same mailbox, so reads at the same moment wait their turn
  in [its queue](#the-mailbox-queue), and one still waiting at its deadline answers 502.
  It covers the month's whole opening hours at a 30-minute interval. Only `availabilityView` is read, one
  character per half hour from the window's start in absolute time, so a summer-time change moves nothing.
  `scheduleItems` carry colleagues' meeting subjects and are never read, logged or stored. A consultant whose
  calendar is answered with an `error`, or not at all, counts as busy, with one warning per such consultant that
  carries their Entra object id and the reason: Graph's `responseCode` for an entry in error (such as
  `ErrorMailboxStoreUnavailable`), `NoEntry` where Graph answered no entry for their address, and `MailboxRefused`
  where their mailbox refused the call. An entry in error also logs Graph's `message`, which can name the
  consultant, because a code such as `5016` says only that a proxy request failed and the real cause is in the
  message. An entry for an address that is no consultant's counts for no one. When no consultant's calendar is
  answered without an error, an empty answer included, the read and the booking's recheck log those warnings and
  then answer `502 bad_gateway` with a cause that carries only the number of entries Graph answered, so the cause is
  logged once by whoever catches it.
- **A time is offered when at least one consultant is free at it**, not held by
  [our own attempts](#our-own-attempts) and within [their dates](#the-consultants-dates), and it is not on
  [a closed day](#the-closed-days). The rules are constants in
  `MeetingHours`: a 30-minute grid on the hour and half hour, every day 08:00 to 20:00 Copenhagen time, at least
  30 minutes ahead, and before the same Copenhagen time two months from now.
  A month with no time left, one wholly past that horizon or wholly closed included, answers an empty list without
  calling Graph.
- **A Graph failure answers `502 bad_gateway`**: an error answer, a body the SDK cannot parse (a gateway's HTML
  page, plain text or broken JSON), an unreachable Graph, an identity that cannot get a token, and a read still
  running after 8 seconds, members and free/busy together. A caller who leaves gets no 502. A 403 means the
  identity lacks a Graph app role or the Exchange scope
  ([the rights](../../../bicep/README.md#the-graph-identity-and-its-calendar-rights)). As a 502 it reaches Sentry
  and the log with a cause that holds the statuses Graph answered, its error code and its message (no code or
  message once the resends are spent), which can name a user and their object id. Sentry groups these issues by
  where in the code the failure happens, not by the message (measured), so another status sequence or Graph code
  joins an existing issue.

### The cache

`GraphMeetingScheduler` keeps what Graph answers for a month, the consultants and each one's free half hours over the
month's whole opening hours, in memory for one lifetime (`FreeTimesLifetime`), about 21 minutes with today's interval
and retries. [The refresh](#the-free-times-refresh) fills it every 15 minutes, so a customer's read is answered from
memory. The lifetime is derived in code as the refresh's interval plus the upper bound on a run
(`Schedule.MaxRuntime`, 6 minutes 6 seconds today), so a run that starts on time replaces an entry before it expires
even when Graph is slow and every retry runs, and a change to the interval, the horizon or the retries moves it with
them. A read misses it, calls Graph and waits its turn in [the mailbox queue](#the-mailbox-queue) only during the first
run after the API starts, for a month the refresh could not keep, and for the furthest month in the minutes between the
horizon first reaching one of its times and the next run, at most 15.

- **Keyed by the calendar month**, not by `monthOffset`, which names another month once a month boundary has passed.
- **An answer is kept when at least one consultant's calendar came back.** A failed read, and one in which no
  consultant's calendar was answered, throws before anything is stored. A consultant whose calendar came back with an
  `error`, or not at all, counts as busy in what is kept, so they look fully booked for one lifetime each time such an
  answer is stored, and so for as long as their calendar stays unanswered. Not keeping such an answer would let one
  consultant's broken calendar turn the cache off for every customer.
  [The refresh](#the-free-times-refresh) asks Graph again on every attempt, and raises one issue per run naming every
  consultant whose calendar is still unanswered at the end for a fault of ours.
- **Two reads that miss at the same moment each call Graph**; they share no call. That changes once a measured wait
  in [the mailbox queue](#the-mailbox-queue) shows it is worth it.
- **The rules that change by the minute are applied on every read**, above the port: the notice, the horizon,
  [the closed days](#the-closed-days), [our own attempts](#our-own-attempts) and
  [the consultants' dates](#the-consultants-dates). None of them waits out the lifetime.
- **A meeting a consultant puts in Outlook shows up to 15 minutes late** in the free times while the refresh keeps
  that month on its first attempt, and up to one lifetime, about 21 minutes today, when it keeps it only on a retry or
  not at all. The booking's recheck is never cached, so it does not offer that consultant, and refuses the time when no
  other consultant is free at it.
- **A meeting a consultant cancels or moves frees its time within one lifetime.** The entry keeps when its read began,
  and [our own attempts](#our-own-attempts) count a `booked` row against it, so the next read shows the time free, and
  the booking's recheck at once.
- **It lives in the process**, as the queue does: replicas would each keep their own, each with its own refresh. An
  entry for a month that has passed stays until the process restarts.

### The free times refresh

`MeetingFreeTimesRefresh`, a background service, reads every month the calendar can show into [the cache](#the-cache)
when the API starts and every 15 minutes after, so a kept month is replaced before its lifetime is up, however long
the run takes within its runtime.
`AddPlatformMeetingsGraph` registers it only where both Graph keys are set, beside the scheduler over the API's
managed identity; the internal overload that registers the scheduler over a test's scripted Graph does not. So
locally, in the tests and wherever [the stub](#the-stub) answers, nothing runs.

- **The months are the ones a request reads**: from the current month to the horizon in `MeetingHours`, less any with
  no time left. `MeetingSlotsService.MonthsWithSlotsLeft` gives them, beside `GetSlotsAsync`, so a changed horizon
  moves both. A month whose remaining times all fall on [closed days](#the-closed-days) is still read, which costs a
  Graph read and nothing else.
- **Each month is read past its kept entry**, and kept as a read that misses keeps it: any answer with at least one
  consultant's calendar, for one lifetime. The months are read at the same time, each retrying on its own, so one
  month's waits hold up no other. The refresh holds at most one read fewer than
  [the mailbox queue](#the-mailbox-queue) has slots, so however many months the horizon reaches, the refresh alone
  never fills it; a retry's wait holds no slot.
- **A month that fails is retried after 30 seconds, 1 minute and 2 minutes**, through `JobRetry`, the Polly retry plan
  it shares with the bank list refresh and the two purges, built without Polly's telemetry, so Polly logs nothing of
  its own. A read that throws fails, and so does an answer in which a consultant's calendar came back with an `error`
  or not at all, though it is kept, so a calendar that recovers within the run is picked up. Polly retries nothing
  once the host has stopped, and a read that fails from then on counts as the stop, not as a failed attempt, though a
  stop landing just as a retry begins can still log one warning. Each failed attempt with a retry left logs a
  warning. A month whose fourth attempt throws logs an error, or, where an earlier attempt in the run was kept, a
  warning that says so. Each carries the month, the attempt and the reason: Graph's statuses, code and message (no code or
  message once the resends are spent), the exception's type, or `NotEveryCalendarAnswered`. None raises an issue.
- **A month counts as kept once any attempt in the run kept a read of it**, though its fourth attempt still lacks a
  consultant's calendar or throws. It logs no error and does not fail the run, and the calendars its last kept read
  left unanswered count for the issue. Once every month is done, the run raises one issue that names every consultant
  left unanswered for a fault of ours, each once however many months left them so (`UnansweredCalendarIssue`, through
  `IIssueReporter`).
  Ours are the reasons only we can fix, both set-up faults (`GraphMeetingScheduler.IsOurFault`): `MailboxRefused`, a
  mailbox outside our Exchange scope, and `NoEntry`, where Graph's answer has no entry for the consultant's address.
  An address Graph cannot resolve comes back as an entry in error instead, such as `ErrorMailRecipientNotFound`. That
  and `ErrorNoFreeBusyAccess` are IT's to fix, not ours: the group's addresses come from Entra, so a missing mailbox
  or licence is IT's. Every other reason in Graph's own code, such as `5016` or `ErrorMailboxStoreUnavailable`, is
  Microsoft's, and so is an entry in error with no code. Neither IT's nor Microsoft's raises an issue, as a provider
  outage raises none: each shows only as the warnings, one per such consultant per attempt with Graph's message, and
  the refresh's one per retry, which
  [Backend: Weekly operations (production)](https://finobo-group-aps.sentry.io/dashboard/6733176/) shows by consultant
  and reason. A run that leaves no consultant unanswered for a fault of ours raises nothing. The issue's context
  lists, under `consultants`, each one's Entra object id and reason; nothing about a customer is in it. The issue
  reaches `API: error reported (production)`, so Teams hears of it on every run while a fault of ours lasts, until
  someone assigns the issue in Sentry, which is also how to quiet a consultant who stays broken: nothing remembers
  that an issue was already raised. It is one error per run however many consultants it names, so while a fault of
  ours lasts it is four to five an hour, since the refresh runs at start and then every 15 minutes, and a restart adds
  one. That stays under the more than 5 an hour of `All apps: errors in latest release high (production)` until
  restarts add runs: two in one hour can reach six, and that alert then posts too.
- **Each run checks in to the cron monitor `meeting-free-times-refresh`**, failed when every attempt of a month threw
  and ok otherwise, so the [alert](../shared/telemetry/sentry/alerts.md) is the signal. A run the API's stop cuts
  short, as a deploy or restart does, checks in ok. A run takes seconds while Graph answers. The monitor's runtime is
  an upper bound: every read of every month to the horizon at its 8-second deadline, counted end to end, plus one set
  of the 3.5 minutes of waits, plus a minute. A mailbox wait sits inside a read's deadline, and a wait for one of the
  refresh's read slots lasts only while other reads hold every slot, so counting every read end to end covers both. A
  longer horizon lengthens the runtime, and the cache's lifetime with it, with no other change.
- **A month left failing is read live again.** Once its kept entry has expired, a request for it calls Graph as
  before and can answer 502, until a later run keeps it.

### Our own attempts

On every read, `MeetingSlotsService` reads the attempts that hold a consultant during the month's remaining times, one
query of `platform.meeting_booking` (`ListHoldsAsync`). A row that holds its consultant by
[the consultant choice](#the-consultant-choice)'s rule, against the start of the read the free times come from, takes
them out at every time it overlaps, and a time stays while at least one consultant free at it is left. The read's
start is the cached one's, not the request's, since [the cache](#the-cache) may hold a read that missed a later
booking. So a booking needs no cache invalidation: the consultant it took leaves that time at the next read, and a
time at which our own attempts hold every consultant free at it is not offered. A failed read answers `500`.

### The closed days

`platform.meeting_closed_day` holds the Copenhagen dates the link offers no time on, one row per date with a Danish
`name` (`Langfredag`, `Juleferie`). `MeetingSlotsService` drops every slot on one above the `IMeetingScheduler` port,
so the Graph scheduler and [the stub](#the-stub) both honour it.

- **Read on every request, never cached**: one query over the days of the month's times past the notice and before
  the horizon, before Graph is asked, so a row added or removed changes the next read. A month with no such time
  reads nothing.
- **Nothing is computed.** The schema script seeds skærtorsdag, langfredag, 2. påskedag, Kristi himmelfartsdag
  and 2. pinsedag for 2026 to 2030, and every day from 24 December to 1 January for each Christmas from 2026 to
  2030. Grundlovsdag stays open, except in 2028, when it is 2. pinsedag. A later year, or any other closed day, is a
  row someone adds.
- **For now a row is added or removed with SQL.** The API's own role may only read the table, so the statement runs
  as `finobo_definer`, the one role in the backend policy that may write it. Writing through the API comes with the
  admin endpoint the admin frontend needs.
- **The table is backend-only**, like [the attempt log](#the-attempt-log): no grant or policy for `authenticated`.
- **A failed read answers `500`**, and so does every free-times read on a host without a database.
- **Every booking reads it too.** On a closed day [the reservation](#the-consultant-choice) gets no candidate, so the
  attempt is logged `blocked` and answered `409 conflict`. The check sits in the reservation, so a retry of a booked
  meeting still answers `already_booked`. With Graph it runs after [the recheck](#the-booking), so a booking on a
  closed day still costs one Graph read, and a Graph failure there answers `502 bad_gateway` first. A failed read of
  the table settles the attempt `failed` and answers `500`.

### The consultants' dates

A consultant counts at a time only when their [row](#the-consultant-table) has `first_name`, `last_name`,
`hubspot_owner_id` and `active_from`, and the time's Copenhagen day is on or after `active_from` and before
`inactive_from`. So `active_from` a week out offers their times from that day on, and `inactive_from` = 1 December
offers them up to 30 November. A group member without such a row never counts, and a row for someone no longer in the
group changes nothing, since the consultants still come from the group.

- **The owner id is required** so a meeting is booked only with a consultant the
  [HubSpot upload](../shared/hubspot-upload.md#the-owner) can write it with. A new mail can still clear the id after the
  booking.
- **A blank name or owner id counts as none**, so a column cleared with `''` reads as one cleared with `null`, to the
  upload and the consultant sync too.
- **Read on every request, never cached**: `MeetingSlotsService` reads the month's consultants' rows in one query
  (`ListBookableDatesAsync`), so an edited row changes the next read without a deploy. A failed read answers `500`.
- **Every booking reads them too**, after [the closed days](#the-closed-days): `MeetingsService` hands
  [the reservation](#the-consultant-choice) only the candidates within their dates on the requested day, in their
  order. None left answers `409 conflict`, logged `blocked`, and a failed read settles the attempt `failed` and
  answers `500`. A retry of a booked meeting still answers `already_booked`, since the reservation checks the
  person's own meetings before it picks a consultant.
- **No consultant within their dates raises nothing**: the link just offers no time, as in an environment whose rows
  are not filled yet.
- **A meeting booked before an `inactive_from` stays.** Nothing moves or cancels it.

### The mailbox queue

Outlook allows about 4 concurrent requests per app and mailbox (Microsoft's documented limit, not measured
here) and answers more with 429. So `MailboxQueueHandler` keeps at most 4 requests to one mailbox on the wire
(`/users/{id}/…`, keyed by the id the scheduler names it by), and a fifth waits in the API for one of them to be
answered. A request to no mailbox, such as the group's members, is not queued.

- **A resend waiting out `Retry-After` holds no slot.** The handler is the last in Graph's middleware, inside the
  SDK's retry handler, so a slot is held only while a send is on the wire.
- **The wait counts against the deadline.** A read still waiting at its deadline (8 seconds, a booking's 6) answers `502 bad_gateway`, as
  a read cut short anywhere does. A creation still waiting for its first send at its 6 seconds was never sent,
  so the attempt settles `failed` and answers `502 bad_gateway`, not `unknown`.
- **The queue lives in the process.** It holds while the API runs one replica; replicas would each keep their
  own and could again send more than 4 at once.

## The consultant table

`platform.finobo_consultant` holds a row per member of the consultant group, keyed by their Entra object id, which
the [HubSpot upload](../shared/hubspot-upload.md#the-owner) reads a booked meeting's owner from.

| Column | Filled by |
| --- | --- |
| `email`, `first_name`, `last_name` | the consultant sync, from Graph's `mail`, `givenName` and `surname` |
| `hubspot_owner_id` | the consultant sync, from HubSpot's owners by the mail |
| `active_from`, `inactive_from` | a person, by SQL; in dev, its previews and staging the sync fills an empty `active_from` |
| `photo` | the consultant sync, from Graph's 96x96 photo as a data URI; null for a consultant without one |

`active_from` is the first Copenhagen date the consultant can be booked and `inactive_from` the first they cannot.
An empty `active_from` is inactive, an empty `inactive_from` is no end, and a check refuses an `inactive_from` on or
before `active_from`. [The free times and the booking](#the-consultants-dates) read the dates on every request.

```mermaid
flowchart LR
    Start(("API start,<br/>then every 24 hours")) --> Members["Graph: the group's members"]
    Members --> Save["insert or update each row:<br/>mail and names"]
    Save -- "no owner id" --> Lookup["HubSpot owners.lookup<br/>by the mail"]
    Lookup -- "found" --> Store["store the owner id"]
    Save --> Photo["Graph: the member's photo"]
    Photo -- "changed" --> StorePhoto["store the photo,<br/>or none on a 404"]
    Members -. "Graph or the database failed" .-> Sentry["Sentry issue"]
    Lookup -. "a lookup failed" .-> Sentry
    Photo -. "a read failed" .-> Sentry
```

**The consultant sync**, `ConsultantSync` in `FinoboPlatform.HubSpotUpload`, is a hosted service that runs when the
API starts, since a preview's database is new after each deploy, and then every 24 hours. `AddHubSpotUpload`
registers it only where the [upload](../shared/hubspot-upload.md#registration) runs and both Graph keys are set, so
it never runs locally, in the tests or in the host `dotnet build` starts. Dev and its previews scale to zero
replicas, so a replica there seldom lives 24 hours: the sync runs on each cold start instead, and a failure that
persists raises its issue once per cold start.

- **It never deletes a row** and never writes the dates, but for the activation below, so a member who leaves the
  group keeps their row.
- **It reads the members through the scheduler's own call**, [the consultants](#the-free-times) above, so it needs
  no right the free times do not.
- **It reads each member's photo every run**, through the scheduler's Graph client, so the read waits its turn in
  [the member's mailbox queue](#the-mailbox-queue), takes at most a read's 8 seconds and needs `ProfilePhoto.Read.All`
  ([the rights](../../../bicep/README.md#the-graph-identity-and-its-calendar-rights)). The row is written only where
  the photo differs from the stored one, in the statement that compares them. A 404 is a consultant without a photo
  and stores null. Any other answer keeps the stored photo: a 4xx or 5xx, a 429, 503 or 504 only once the SDK's
  resends are spent, a 2xx that is not an image or is empty, the deadline, a lost connection or no token. So does a
  save the database refuses. Photos almost never change, so the stored one stays good.
- **A new mail clears `hubspot_owner_id`** in the statement that saves it, since HubSpot finds the owner by mail,
  and the same run looks the new mail up. A change of case alone keeps it, since HubSpot ignores case.
- **Only a row without an owner id is looked up**: `GET crm/v3/owners/?email={mail}&limit=1`, inside the upload's
  call budget. HubSpot matches the mail regardless of case (measured in the sandbox), so it goes as Graph gave it,
  in the query string, which the HubSpot client neither logs nor hands Sentry. A mail with no owner leaves the id
  empty, raises nothing, and is asked about again the next day.
- **A failure is a Sentry issue**, plus a warning line. It carries the exception's type, HubSpot's kind and status,
  the scheduler's description of Graph's statuses, error code and message (no code or message once the resends are
  spent), or the type of the exception's cause, never a message from HubSpot or the database. "The consultant sync
  failed, so the consultant table waits for its next run" is Graph, the database or anything else stopping the run.
  "The consultant sync could not look up a HubSpot owner, so the consultant waits for its next run" is raised once
  per run however many lookups failed: a 403 for a key without `crm.objects.owners.read`, a 429, a 5xx or a
  timeout. The other members are still looked up, and the next run is the retry. "The consultant sync could not read or save a consultant's photo, so their
  stored photo stays" is raised the same way, once per run however many photos Graph or the database failed, so a
  missing `ProfilePhoto.Read.All` is seen, and the other members' photos are still read. Any other exception in a
  photo's read or save is a bug and stops the run with the first issue. A stop raises nothing. A run that finishes
  logs one Information line with the member count, the failed lookups and the failed photos; one that fails logs only
  the warning.

**The non-production activation.** `Meetings:Graph:ActivateConsultants`, `false` by default, makes the sync fill an
empty `active_from` with today's Copenhagen date, so a test environment's rows have a start without anyone setting
one. `bicep/api.bicep` sets it in dev, its previews and staging and never in prod. A set `active_from` is never
changed, one emptied there is filled again by the next run, and a row whose `inactive_from` is today or earlier
keeps an empty one, since the check would refuse it.

**Setting the dates by hand.** A person sets `active_from` to start a consultant in prod, `inactive_from` to stop one
anywhere, and clears an owner id with `null` to have it looked up again, with SQL run as `finobo_definer`
([connecting](../../setup/database-access.md)). Prod takes the same VPN as dev and staging, and an active PIM
assignment on `Platform Prod Database` as well (D198). The sync still does not fill `active_from` there.

```sql
set role finobo_definer;
update platform.finobo_consultant set active_from = '2026-12-01' where email = 'consultant@finobo.dk';   -- from 1 December
update platform.finobo_consultant set inactive_from = '2027-02-01' where email = 'consultant@finobo.dk'; -- up to 31 January
update platform.finobo_consultant set inactive_from = null where email = 'consultant@finobo.dk';         -- no end again
update platform.finobo_consultant set hubspot_owner_id = null where email = 'consultant@finobo.dk';      -- looked up in HubSpot on the next run
```

## The self-booking in HubSpot

After either 200, `booked` or `already_booked`, `MeetingsService` hands the email in the body and the booking to the
[HubSpot upload](../shared/hubspot-upload.md), beside [the invitation](#the-invitation)'s send, once the answer is out
([why](#how-long-a-booking-can-take)). The upload queues `leadtype__c` = `Diamant` and
`konverteringspunkt__c` = `Diamant: Selvbook` for that contact. A Graph booking's `booked` write also carries the
meeting and its consultant's Entra object id. The upload logs it as a HubSpot meeting on the contact,
keyed on the Graph event id, with the consultant as its owner, and sets the same owner on a contact that has none.
A consultant whose [row](#the-consultant-table) has no owner id gets nothing written and raises an issue
([the owner](../shared/hubspot-upload.md#the-owner)). A stub booking has no event id, and `already_booked` names
none, so neither carries a meeting or a consultant. Every error answer queues nothing.

- **Marketing consent is required to book** (René, 2026-10-26). The request carries `consents` as the
  upload's other callers do, and without a grant of `marketing_information` the answer is
  `400 bad_request` before the scheduler is asked, so nothing is booked or queued. The other callers skip
  the write instead, through `MarketingConsentGate`.
- **The upload never throws**, and it sends after the answer, so the queue never changes the answer or delays it.
  A self-booking that is not queued raises its issue with the booking's id as well as the message id.
- `MeetingsModuleStartup` registers `NullHubSpotUpload` with `TryAdd`, so the real upload, registered
  first, replaces it wherever the Service Bus queue and a HubSpot access token are both configured.

## The stub

`StubMeetingScheduler` calls nothing, so a booking lands in no calendar. It is the whole port where
[the Graph keys](#the-free-times) are not both set: locally, in the tests, and in an environment with no group yet.

- **Its free times** are both consultants at 10:00 and 13:30 Copenhagen time on each of the first three days left
  in the requested month, from tomorrow in the current one. The free times then apply the horizon,
  [the closed days](#the-closed-days) and [our own attempts](#our-own-attempts) as for Graph, so a month past the
  horizon is empty, and a time goes once both consultants are booked at it. It never answers `502`. Its calendar never
  shows a booking, so its free times and its booking count every `booked` row, as if settled after the read.
- **Its consultants** are two fixed ones, Dennis and Louise, offered in that order at every time. The
  first booking at a time gets Dennis, an overlapping one Louise, and the next `409 conflict`.
- **They count only with [rows](#the-consultants-dates)**, as Graph's consultants do. The development seed,
  `Sql/Seed/development_consultants.sql`, which `pnpm dev:infra` applies with `--seed`, gives both a complete row
  started in the past, so a local API offers their times. Without those rows, as in an environment with no group yet,
  the stub offers no time and refuses every booking `409 conflict`.
- **Its booking** is the requested start, 30 minutes long, `booked` with the consultant
  [the reservation](#the-consultant-choice) chose, answered with the seeded row's first name. The seed stores no photo,
  so `photo` stays null. It has no event, so [the lookup](#a-meeting-cancelled-or-moved-in-outlook) never asks for it,
  and the stub would find none.
- **It accepts any start but one on [a closed day](#the-closed-days)** or outside both consultants' dates, a past,
  out-of-hours or off-grid one included, where [the booking](#the-booking) has no candidate for one.
