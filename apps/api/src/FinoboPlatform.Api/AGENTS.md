# AGENTS.md — apps/api/src/FinoboPlatform.Api

The ASP.NET Core host: its folder layout, the carve-outs that name its folders, the contract and OpenAPI reference pages, and the first three binding rules. Module code has its own file in `Modules/`.

## Layout

```
FinoboPlatform.Api/             the host: endpoints, DI, middleware, the OpenAPI document
  Modules/<Module>/             endpoints, routes, request and response DTOs, the module's DI
  Modules/Stub/<Name>/          temporary: fixed data until the real endpoint ships (stub-endpoint skill)
  Auth/                         the .RequireAuth() surface, the policies, the refusal handler
    Schemes/                    the authentication schemes and the bearer reader
    Requirements/               the authorization requirements and their handlers
  OpenApi/                      Document/, RequestValidation/, ResponseValidation/
  Errors/                       the envelope writer, its middleware, the 404 fallback
  Http/                         header and cookie names shared with apps/web
    RateLimiting/               the named policies and the limiter's wiring
    TrustedProxy/               the forwarded-header options and the attributed client IP
  Telemetry/                    the analytics wiring; Logging/ and Sentry/ below it
  Configuration/                Key Vault where a vault address is set, and its startup check
  Database/                     persistence where a connection string is set, and its startup checks
  HubSpot/                      binds the HubSpot section and registers the transport once
  Sms/                          the SMS client, registered once for every module that texts
```

## The carve-outs

These placements are not free choices. Each is the kind of thing a later reader "tidies up".


- **`OpenApi/ResponseValidation/`, not `OpenApi/ResponseContract/`.** The same collision one step
  further out: `ResponseContract` is a type inside the folder.
- **`Auth/Requirements/`, not `Auth/Metadata/`.** `Microsoft.AspNetCore.Http` is an implicit using,
  so `Metadata` already resolves, and an `Auth.Metadata` namespace would leave a latent `CS0104`
  under any later bare use of it.

## Deep reference

Read the relevant page before you touch that area.

| Area | Read it before | What it covers |
| ---- | -------------- | -------------- |
| [The contract pipeline](../../../../docs/api/reference/contract-pipeline.md) | adding or changing an endpoint | `openapi.json` as a committed build artifact, how it is gated, and [how architecture rule 6 survives](../../../../docs/api/reference/contract-enforcement.md) |
| [Schema emission](../../../../docs/api/reference/schema-emission.md) | declaring a request or response DTO | what a C# declaration publishes: the serializer settings, the attribute traps, and where `required` comes from |
| [Published descriptions](../../../../docs/api/reference/published-descriptions.md) | writing or changing a doc comment on a published DTO | which comment forms reach `openapi.json` as a `description` and which reach nothing |
| [Contract enforcement](../../../../docs/api/reference/contract-enforcement.md) | making rule 6 hold on a new endpoint | request validation and response validation, and which half CI holds |
| [What belongs to no feature](../../../../docs/api/reference/cross-cutting.md) | wiring anything into the host | host construction running during `dotnet build`, factory registration, and testing per-request behaviour |

The first three of the six binding rules (see [the deep reference](../../AGENTS.md#deep-reference) in `apps/api/AGENTS.md`) come from the reference pages above:

1. **Every endpoint carries an explicit `operationId` and tag** (`OpenApiDocumentTests`). The id
   names its route constant (`getHealth` becomes `GET_HEALTH_ROUTE`).
2. **Commit the `openapi.json` that `dotnet build` rewrites**; CI fails on drift.
3. **A request DTO is `public`** (`RequestDtoTests`). Two more shape rules go with it.
   A **response** DTO is a record and a **request** DTO is a class with settable properties,
   because the emitter publishes a record's constructor parameters as required and a property
   only when it carries the C# `required` modifier. So a response whose contract has a genuinely
   `.optional()` key declares its members as `required` properties instead of positionally. A
   route parameter constrained to a set is a `string` with `[AllowedValues]`, never an enum,
   because enum route binding is `Enum.TryParse` over member names and ignores the wire values
   the document publishes. [The contract pipeline](../../../../docs/api/reference/contract-pipeline.md)
   has the measurements.
