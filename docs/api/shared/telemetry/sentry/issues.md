# Issues

## The 4xx-versus-5xx seam, and the one thing it also catches

`ExpectedClientErrorFilter` is a Sentry `IExceptionFilter`. It suppresses an
`AppException` below 500, a framework 4xx, a `ServiceUnavailableException`, whose cause
has already raised its own Issue, and a `BadGatewayException` marked `IsProviderOutage`, and
reports everything else. Getting
that split wrong fills Issues with wrong-password events and drowns out the failures
that need a human.

**A provider's own outage is a 502 with no Issue.** A provider that timed out, could not be reached
or answered 5xx is not ours to fix, so the code throws `BadGatewayException` with
`IsProviderOutage` set. The client gets the same 502 `bad_gateway` as for any other upstream
failure, and `PlatformExceptionHandler` still logs it at `Error`. A 4xx to our call, a body that is
not JSON or has changed shape, and a missing configuration leave it unset, so they stay Issues.
Only Råd til Bolig's calls mark it today.

It is a marked 502 and not a `ServiceUnavailableException` because the web app treats 503
differently from 502 (`verifySession`, for one), and the customer's status and error envelope
stay as they were. The suppression covers Issues only: a marked 502 is still a 5xx span and counts in
`API: 5xx share high`. The expected answers stay silent as before: a 404 for an unknown address
and Råd til Bolig's `tinglysning_unavailable`.

**The filter also suppresses a deliberate `SentrySdk.CaptureException`**, which is worth
knowing before writing code that depends on the opposite. The SDK applies
exception filters inside the client rather than only on the automatic path. So a
module that genuinely wants a 4xx in Sentry cannot get it by calling
`CaptureException` — it needs a message capture, or an exception outside the
hierarchy. `SentryPipelineTests` pins both directions.

## Reporting an Issue on purpose

`Core/Telemetry/Interfaces/IIssueReporter.cs`, implemented by `SentryIssueReporter` over the
container's `IHub` and registered by `AddPlatformIssueReporting`. Two methods, one per
level, and both are **message** captures on purpose: an exception capture would be
filtered as above, and a `PostgresException` carries Postgres's `Detail`, which is the
row values a database error context exists to drop.

**The port exists because an `ILogger` line cannot do this job.** `MinimumEventLevel`
is `None`, so a log line becomes a breadcrumb and never an Issue — a module that wants
an operator to see a failure it did *not* report to the caller has no other channel.

Two things about the adapter are deliberate. It goes through **`IHub`** rather than
the static `SentrySdk` facade, because the hub is what the container holds and what a
test can capture from, where the facade reaches a process-global hub that outlives any
one host. And it **configures a scope per capture** rather than pushing onto the
ambient one: the extras belong to that event and nothing else, and an ambient mutation
would leak them into every later event on the same request.

**An Issue raised here is grouped by its title**: the adapter sets each capture's fingerprint to
the message, so one title is one Issue whatever stack the SDK attached, which can differ between
captures of one problem. The release that set it opened a new Issue once for each title already
in Sentry, at that title's first event after the deploy.

These call it, each for a failure its own caller is not told about; the Entra mail router's caller
sees only a 502:

| Caller | What it reports |
| ------ | --------------- |
| `AddressService` | a property lookup Råd til Bolig refused or answered unreadably, or one with the integration not configured, while enrich answers with the picked address alone ([when the provider has no answer](../../../modules/address.md#when-the-provider-has-no-answer)). A timeout, no connection and a 5xx raise nothing |
| `Registration` | a rollback or abandon step of a failed registration that itself failed (the delete, the detach, the lookup by address, the spend of the flow), and a failed name write |
| `CalculatorsService` | a calculator run the database refused to persist, answered `persisted: false` |
| `MeetingsService` | a booking attempt it could not settle, answered as the scheduler answered, and a consultant's row it could not read for a reason other than the database or a caller who left, answered without it ([the consultant's photo](../../../modules/meetings.md#the-consultants-photo)) |
| `BankListRefresh` | a bank list refresh a request started that failed, or the daily run's once every attempt failed, while the stored list or a 503 is served ([the bank list](../../../modules/onboarding.md#the-bank-list)) |
| `OnboardingEndpoints`, at `POST /onboarding/calculate` | a bank list it could not read, while the calculation goes on without the bank ([the bank on the calculation](../../../modules/onboarding.md#the-bank-on-the-calculation)) |
| `AddressEndpoints`, at `POST /address/enrich` | a bank list it could not read, while the lookup answers without a suggested bank ([the suggested bank](../../../modules/address.md#the-suggested-bank)) |
| `MeetingFreeTimesRefresh` | once per run in which a month's last kept read still left a consultant's calendar unanswered for a fault of ours, a refused mailbox or no entry for the address in Graph's answer, naming every such consultant, while those months are kept with them counted as busy. A reason in Graph's own code stays a warning on [Backend: Weekly operations (production)](https://finobo-group-aps.sentry.io/dashboard/6733176/): `5016` is Microsoft's, and `ErrorMailRecipientNotFound` or `ErrorNoFreeBusyAccess` is IT's, since the group's addresses come from Entra ([the free times refresh](../../../modules/meetings.md#the-free-times-refresh)) |
| `UnclaimedCasePurge` | a purge run whose every attempt failed, leaving the cases to the next day's run ([what a failure leaves behind](../../../modules/onboarding.md#what-a-failure-leaves-behind)) |
| `ServiceBusHubSpotUpload`, in the HubSpot upload | a contact write Service Bus may not have queued, while the user's flow carries on |
| `ServiceBusSettlement`, in the HubSpot upload | a write it dead-lettered: rejected, or still failing on the queue's last delivery |
| `ServiceBusUploadProcessor`, in the HubSpot upload | a processor error a person must clear: a missing identity or role, a missing or disabled queue, or a bug in the handler |
| `ConsultantSync`, in the HubSpot upload | a run Graph or the database stopped, and once per run any owner lookups or photos that failed, leaving the consultant table to the next day's run ([the consultant table](../../../modules/meetings.md#the-consultant-table)) |
| `OtpSendHandler`, in the Entra mail router | a one-time code Resend did not take, tagged `service: entra-mail-router` |

Every other Issue is an exception that reached Sentry's middleware and got past `ExpectedClientErrorFilter`.
