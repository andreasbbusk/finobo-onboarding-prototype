# meetings

The meeting link's free times, and a booking of one. A stub scheduler stands in for a calendar:
it answers two fixed consultants and books into no calendar, and no invitation is mailed.

| | Guards and [rate limit](../shared/rate-limiting.md#the-policies) | Answers |
| --- | --- | --- |
| `GET /meetings/slots?monthOffset=0..12` | none, `meetingSlots` | 200 `{ timeZone, slots: [{ startsAt, endsAt }] }`, or `500` when [the closed days](#the-closed-days), [our own attempts](#our-own-attempts) or [the consultants' dates](#the-consultants-dates) cannot be read |
| `POST /meetings/book` | the phone-verified proof cookie, `bookMeeting` per verified number | 200 `{ outcome, startsAt, endsAt, consultant }`, or an error below |

Neither takes a session, since booking is offered on the result page before an account exists.
Booking takes the phone-verified proof instead, and the booking's phone is the number the proof
verified. The email in the body still identifies the person, so a caller with a proof can book on any
address. `bookMeeting` bounds how many a verified number books, counting every request whatever it
answers ([rate limiting](../shared/rate-limiting.md#per-account-and-per-proof-limits)).

The same caller can also learn whether another person has a meeting at a time: their email and an
exact booked start answer `200 already_booked`, and a start overlapping one of their meetings answers
`409 conflict`. The prototype holds no real customer, so this read is accepted.

```mermaid
flowchart TD
    Req(("POST /meetings/book")) --> Proof{"live proof cookie?"}
    Proof -- "no" --> F403["403 forbidden"]
    Proof --> Valid{"body valid?"}
    Valid -- "no" --> B400["400 bad_request"]
    Valid --> Running{"another attempt by this<br/>person still running?"}
    Running -- "yes" --> P409["409 in_progress, retry later"]
    Running -- "no" --> Overlap{"overlaps a meeting<br/>the person has?"}
    Overlap -- "booked at the same start" --> Already(("200 already_booked,<br/>that meeting"))
    Overlap -- "booked at another start" --> C409["409 conflict, pick another time"]
    Overlap -- "no" --> Free{"a consultant free at that<br/>time and within their dates?"}
    Free -- "no" --> C409
    Free --> Book["the stub books the meeting<br/>with the first one free"]
    Book --> Booked(("200 booked"))
```

- **`booked` and `already_booked` are both 200 with the same body.** The generated client cannot see
  the status, so `outcome` is what tells them apart. `already_booked` is the person's meeting at the
  requested start, with the end it was booked with.
- **`in_progress` and `not_confirmed` are codes of their own.** `in_progress` asks the caller to wait
  and retry, where `conflict` asks for another time. The stub never answers `not_confirmed`, which
  means the meeting may or may not exist.
- `startsAt` and `endsAt` carry the `Europe/Copenhagen` offset, and `monthOffset` counts months in that
  zone. `MeetingCalendar` in `Core` holds both the zone and the twelve-month window.
- **The endpoints sit on the `IMeetingScheduler` port**: the free times through `MeetingSlotsService`,
  which applies the opening hours, [the closed days](#the-closed-days), [our own
  attempts](#our-own-attempts) and [the consultants' dates](#the-consultants-dates), and the booking
  through `MeetingsService`, which logs the attempt around it. `StubMeetingScheduler` implements the
  port.
- **No invitation and no HubSpot write go out.** `NullMeetingInvitations` logs the booking's id and
  drops the invitation, and `NullHubSpotUpload` drops the self-booking.
- **`MeetingsService` reports each attempt's outcome to PostHog**; the events are in
  [analytics](../shared/telemetry/analytics.md#the-events), and nothing is sent without a project token.

## The attempt log

Every booking request that passes validation leaves one row in `platform.meeting_booking`.
`MeetingsService` reads and writes it around the call to the scheduler, each step in a short
transaction of its own.

- **Before the scheduler is asked**, the attempt is inserted as `pending`, with a 60-second lease
  (`MeetingsService.Lease`). Once the scheduler gives the meeting's length, [the guard](#the-guard)
  stores the requested end in `ends_at`, and [the consultant choice](#the-consultant-choice) stores the
  consultant in `consultant_id`.
- **Once the scheduler answers**, the row is settled and the lease cleared: `booked`, `rejected`,
  `failed` (nothing was booked) or `unknown`. The stub settles `booked`, or `blocked` for a refusal.
- **No email is stored.** `email_key` is HMAC-SHA256 of the trimmed, lowercased email under
  `Meetings:EmailKeySecret`. A host without it, or without a database, answers every booking `500`,
  before the scheduler is asked and before the body is validated.
- **A row is kept 30 days** (`MeetingsService.Retention`, `expires_at`), and a `booked` or `unknown` row
  at least through the day of its meeting in Copenhagen. Each booking first deletes every expired row,
  in the transaction that inserts its own.
- **A database failure on the first write answers `500`** before the scheduler is asked. A failed
  settle raises a Sentry issue with the exception's type, and the row stays `pending`, so [the
  guard](#the-guard) answers the person `409 in_progress` until its lease has run out, and treats it as
  `unknown` after that.
- **The table is backend-only**: no grant or policy for `authenticated`. A booking has no session and
  can come before the account exists, so the rows are written as the backend and name no person.

## The guard

A person may hold several meetings, but never two at overlapping times. The requested
`[start, start + the meeting's length)` overlaps a row's `[starts_at, ends_at)` when they meet: 10:00
and 10:15 overlap on a 30-minute meeting, and 10:00 and 10:30 do not.

1. **One attempt in flight per person.** In the transaction that inserts the `pending` row,
   `MeetingBookingRepository.StartAsync` deletes every expired row, turns the person's `pending` rows
   whose lease has run out into `unknown`, and inserts with `on conflict do nothing` under a partial
   unique index on `email_key` where `status = 'pending'`. Of two requests at once, the second inserts
   nothing, is recorded `blocked` and is answered `409 in_progress`.
2. **The overlap check, once the scheduler gives the length.** `ReserveAsync` locks the attempt's row,
   stores the requested end on it and reads the person's `booked` and `unknown` rows that overlap it.

| The overlapping row | The answer |
| --- | --- |
| `booked` at the same start | `200 already_booked` with its stored start, end and consultant |
| `booked` at another start | `409 conflict` |
| `unknown` | `409 conflict` |
| none | [a consultant is chosen](#the-consultant-choice) |

- **Every refusal leaves the attempt's row `blocked`**, and sends no booking.
- **A `booked` row at the same start wins** where several rows overlap.
- **Fail-closed on `unknown`.** An `unknown` row with no end never reached its reservation, so it
  refuses nothing.
- **`already_booked` is the same booking retried**, so nothing is booked, and the row stays `blocked`.
  Its `consultant` is the one the row holds, answered from [their consultant row](#the-consultants-dates).
- **A row whose time has passed stays as it is.** Only a time that has passed too could overlap it.

## The consultant choice

The scheduler hands the reservation the consultants free at the requested time, best first. In the
transaction of [the guard](#the-guard)'s overlap check, `ReserveAsync` takes `pg_advisory_xact_lock` on
one fixed key, drops every candidate who holds a row overlapping the time, and stores the first one
left in `consultant_id`. The scheduler then books the meeting with that consultant.

- **A row holds its consultant** while it may still hold a meeting: `unknown`, `pending` once reserved,
  and `booked`. A `rejected`, `failed`, `blocked` or `cancelled` row holds no one.
- **The lock is the only guard against a double booking.** Each reservation waits for the one before it
  to commit, so it reads the consultant that one took. There is no unique index on the consultant and
  the time.
- **No candidate left answers `409 conflict`**, and the attempt is logged `blocked` with no consultant.
  A start on [a closed day](#the-closed-days) leaves none, and the reservation gets only the candidates
  [within their dates](#the-consultants-dates) on the start's day.
- **The person's own overlap is checked first**, so a retry of their booked time is `already_booked`,
  not a conflict over the consultant that meeting holds.

A `200` that names its consultant, `booked` or `already_booked`, carries their first name and photo,
read in one query from their row in `platform.finobo_consultant`. The seed stores no photo, so `photo`
is null.

## The free times

`StubMeetingScheduler` offers both consultants at 10:00 and 13:30 Copenhagen time on each of the first
three days left in the requested month, from tomorrow in the current one. `MeetingSlotsService` then
applies the rules in `MeetingHours` above the port:

- A 30-minute grid on the hour and half hour, every day 08:00 to 20:00 Copenhagen time, at least 30
  minutes ahead, and before the same Copenhagen time two months from now. A month with no time left, one
  wholly past that horizon or wholly closed included, answers an empty list.
- **A time is offered when at least one consultant is free at it**, not held by [our own
  attempts](#our-own-attempts), within [their dates](#the-consultants-dates), and not on [a closed
  day](#the-closed-days). The stub never fails and never answers `502`.

### Our own attempts

On every read, `MeetingSlotsService` reads the attempts that hold a consultant during the month's
remaining times, one query of `platform.meeting_booking` (`ListHoldsAsync`). A row that holds its
consultant by [the consultant choice](#the-consultant-choice)'s rule takes them out at every time it
overlaps, and a time stays while at least one consultant free at it is left. A booking needs no cache
invalidation: the consultant it took leaves that time at the next read. The stub's calendar never shows
a booking, so every `booked` row counts. A failed read answers `500`.

### The closed days

`platform.meeting_closed_day` holds the Copenhagen dates the link offers no time on, one row per date
with a Danish `name` (`Langfredag`, `Juleferie`). `MeetingSlotsService` drops every slot on one.

- **Read on every request, never cached**, so a row added or removed changes the next read.
- **Nothing is computed.** The schema script seeds skærtorsdag, langfredag, 2. påskedag, Kristi
  himmelfartsdag and 2. pinsedag for 2026 to 2030, and every day from 24 December to 1 January for each
  Christmas from 2026 to 2030. A later year, or any other closed day, is a row someone adds.
- **A row is added or removed with SQL**, run as `finobo_definer`, the one role in the backend policy
  that may write the table. The API's own role may only read it.
- **The table is backend-only**, like [the attempt log](#the-attempt-log).
- **A failed read answers `500`**, and so does every free-times read on a host without a database.
- **Every booking reads it too.** On a closed day [the reservation](#the-consultant-choice) gets no
  candidate, so the attempt is `blocked` and answered `409 conflict`.

### The consultants' dates

A consultant counts at a time only when their row in `platform.finobo_consultant` has `first_name`,
`last_name`, `hubspot_owner_id` and `active_from`, and the time's Copenhagen day is on or after
`active_from` and before `inactive_from`.

- **The stub's two consultants, Dennis and Louise, count only with rows.** The seed,
  `Sql/Seed/development_consultants.sql`, which `pnpm dev:infra` applies with `--seed`, gives both a
  complete row started in the past. Without those rows the stub offers no time and refuses every
  booking `409 conflict`.
- **A blank name or owner id counts as none**, so a column cleared with `''` reads as one cleared with
  `null`.
- **Read on every request, never cached**: `MeetingSlotsService` reads the month's consultants' rows in
  one query (`ListBookableDatesAsync`), so an edited row changes the next read without a deploy. A
  failed read answers `500`.
- **Every booking reads them too**, after [the closed days](#the-closed-days): the reservation gets only
  the candidates within their dates on the requested day, in their order. None left answers `409
  conflict`, logged `blocked`.
- **A meeting booked before an `inactive_from` stays.** Nothing moves or cancels it.

## The stub

`StubMeetingScheduler` calls nothing, so a booking lands in no calendar.

- **Its consultants** are two fixed ones, Dennis and Louise, offered in that order at every time. The
  first booking at a time gets Dennis, an overlapping one Louise, and the next `409 conflict`.
- **Its booking** is the requested start, 30 minutes long, `booked` with the consultant the reservation
  chose, answered with the seeded row's first name. It has no calendar event.
- **It accepts any start but one on [a closed day](#the-closed-days)** or outside both consultants'
  dates, a past, out-of-hours or off-grid one included, where the booking has no candidate for one.
