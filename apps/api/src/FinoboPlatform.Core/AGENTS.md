# AGENTS.md — apps/api/src/FinoboPlatform.Core

The domain, application services and ports: its folder layout and the placement carve-out for `Errors/`.

## Layout

```
FinoboPlatform.Core/            domain, application services, port interfaces
  Modules/<Module>/             service, domain types, validators, the module's ports
    Calculators/Refinancing/    the Director, the loan mapper and the market port, around the engine
  Auth/                         the phone-verified proof (Proofs/) and the person ports
  Contracts/                    the C# half of packages/api-contracts/shared
  Errors/                       the error codes and the typed exception hierarchy
  HubSpotUpload/                the lead-upload port and the stand-in that drops every upload
  Email/ Sms/ Telemetry/        the outbound ports
  Primitives/ Security/         feature-neutral building blocks; the constant-time comparer
  Timeouts.cs                   the value of every timeout in apps/api; a new timeout's value goes here
```

## The carve-outs

These placements are not free choices. Each is the kind of thing a later reader "tidies up".


- **`Core/Errors/` stays flat.** It holds the exception hierarchy plus the code enum and its wire
  spellings, which are one concern. The only split on offer is a kind bucket (`Exceptions/`),
  which rule 2 of [the folder convention](../AGENTS.md) forbids.
