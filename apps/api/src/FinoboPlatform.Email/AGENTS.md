# AGENTS.md — apps/api/src/FinoboPlatform.Email

The mail library: what it is, why it is a project of its own, and who binds its options.

## Layout

```
FinoboPlatform.Email/           how mail is sent: the Resend client, its stand-ins, AddPlatformEmail
```

## The reference rule

`Email` is a library of its own because the Resend SDK depends on
`Microsoft.AspNetCore.WebUtilities`, which `Infrastructure` may not reference. Every host that
sends mail references it, binds `ResendOptions.From(configuration)` and passes the options to
`AddPlatformEmail`. Without a second argument the send timeout defaults to the API's
`Timeouts.ResendEmailSend`, so a host with a different budget passes its own `Timeouts` entry, as
the router does with `Timeouts.EntraMailRouterResendSend`. `Email` cannot reference the API, so the API sets `LogWhenUnconfigured`
itself, from `PlatformEnvironments.LogsInsteadOfSending`, the rule its SMS client follows too.
The router requires the options complete first, so it never gets a stand-in.
`Core` keeps the port, the message and the templates. `UnitTests` references it only so
`LayeringTests` can read its references.
