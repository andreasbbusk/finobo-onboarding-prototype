# AGENTS.md — apps/api/src/FinoboPlatform.Core

The domain, application services and ports: its folder layout and the placement carve-out for `Errors/`.

## Layout

```
FinoboPlatform.Core/            domain, application services, port interfaces
  Modules/<Module>/             service, domain types, validators, the module's ports
    Calculators/Refinancing/    the Director, the loan mapper and the market port, around the engine
  Auth/                         the request identity (Callers/), the phone-verified proof (Proofs/),
                                the person ports and the revocation floor
  Identity/                     the Entra ports, with Failures/ Results/ Sessions/
  Contracts/                    the C# half of packages/api-contracts/shared
  Errors/                       the error codes and the typed exception hierarchy
  Email/ Sms/ Telemetry/        the outbound ports; Email/Templates/ holds the mail bodies
  ServiceTokens/                purposes, hash, Verification/, Administration/
  Primitives/ Security/         feature-neutral building blocks; the constant-time comparer
  Timeouts.cs                   the value of every timeout in apps/api; a new timeout's value goes here
```

## The carve-outs

These placements are not free choices. Each is the kind of thing a later reader "tidies up".


- **`Core/Errors/` stays flat.** It holds the exception hierarchy plus the code enum and its wire
  spellings, which are one concern. The only split on offer is a kind bucket (`Exceptions/`),
  which rule 2 of [the folder convention](../AGENTS.md) forbids.
