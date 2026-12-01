# Contract enforcement: architecture rule 6, both halves

Rule 6 says the API validates request **and** response. ASP.NET Core supplies neither half,
and the two are supplied by different means, so what is *enforced* and what is only
*published* differ on each side. Read both before adding an endpoint. What a declaration
publishes in the first place is [schema emission](schema-emission.md).

| Half | What the framework does | What supplies the guarantee |
| ---- | ----------------------- | --------------------------- |
| **Response** | serializes whatever the handler returns and checks nothing against the published schema | `ResponseContractTests` against the **committed** document, primary; `ResponseContractMiddleware` against the in-process document outside Production, secondary: the `Prototype` environment is not Production, so the prototype validates every response. **No** per-request validation in production |
| **Request** | minimal API model binding does not run DataAnnotations: an annotated body answering `{"email":"not-an-email"}` gets a 200 | `AddPlatformRequestValidation`: .NET 10's `AddValidation()` plus `RequestValidationProblemTranslator`, which throws a classified `bad_request` rather than writing `ProblemDetails` |

## The response half

1. **Contract tests, primary.** `ResponseContractTests` sends the request and asserts the body
   against the schema in the **committed** `openapi.json`, the file `packages/api-contracts`
   generates from, so the assertion is about the response a client will parse. An endpoint
   is covered by adding a row to `Endpoints`, and forgetting the row fails:
   `OpenApiDocumentTests.Every_documented_operation_has_a_response_contract_case` asserts that
   the operation ids in the document and the ids the rows cover are the **same set**.
2. **Middleware, secondary.** `ResponseContractMiddleware` validates every outgoing JSON body
   against the **in-process** document whenever `ASPNETCORE_ENVIRONMENT` is not `Production`,
   and throws `ResponseContractException` on a mismatch, so drift surfaces the moment a
   developer hits the endpoint. It uses the in-process document because a deployed container
   has no repository to read. An aborted request is skipped, since nobody reads its response
   and its cancelled write may have left the body empty.

Production per-request validation is deliberately absent: it is cost with no benefit once the
first layer holds, and the body buffering below would put every response in memory.

**The contract covers success bodies only.** `openapi.json` documents 200, 201, 202 and 204
responses and no error response, so this half never validates the error envelope. The envelope
is held instead by `CrossLanguageContractTests`, which compares the codes with
`packages/api-contracts/shared/errors.ts`, and by the module suites. Moving to
`ProblemDetails` ([`ADR-error-format.md`](../../adr/ADR-error-format.md)) is when the error
shape would become part of the generated contract.

**That the middleware is mounted is pinned by nothing.** Deleting the
`UsePlatformResponseContract` call from `PlatformPipeline` passes the whole suite
([`shared/README.md`](../shared/README.md#what-this-sequence-is-actually-pinned-by-and-what-it-is-not)).
So layer 2 is a developer-experience mechanism a refactor can silently remove, and **layer 1 is
the only part of the response half the test run holds**. Closing that needs an endpoint that answers
off-contract on purpose, which the real host cannot have.

- **The lookup key is the operation id**, taken from the endpoint name rather than the route
  pattern, which needs no pattern normalisation and is a second reason every endpoint carries
  one.
- **The body is buffered, not streamed.** A mismatch has to be answerable with the error
  envelope, and `ExceptionHandlerMiddleware` can only clear a response that has not started,
  so the middleware mounts **inside** `UsePlatformErrorHandling`.
- **The contract is built lazily, on first use.** `WebApplication` hands its endpoint data
  sources to routing during `StartAsync`, so a document generated before that has an empty
  `paths` and would key nothing.
- **`ResponseContractException` is not an `AppException`**, so it reaches the client as the
  opaque 500 and the detail goes to the log and Sentry: an off-contract response is our defect,
  at the severity that pages.
- **`format` is asserted, not annotated.** `RequireFormatValidation` sits on the one
  `EvaluationOptions` both layers share. In JSON Schema 2020-12 `format` is an annotation, so
  by default a body answering `"email": "nope"` for a `format: email` property produces no
  violation. The default is not even uniform: a subschema reached through a component `$ref`
  asserts `format` anyway, while a shape the emitter published inline does not, so without the
  switch enforcement would depend on whether the emitter hoisted the shape. The OpenAPI-only
  formats (`int32`, `int64`, `double`, `float`) are unknown to the library and stay
  annotations. `ResponseContractTests` carries one case per side, and only the inline one
  tells whether the setting is doing anything.
- **An extra property is caught at the top level only.** The emitter writes no
  `additionalProperties: false`, and the generated client is `strictObject` (N10), so a
  response that grew a field would be a client-side parse failure every server-side test
  called fine. `ResponseContract.Compile` adds `unevaluatedProperties: false` to the wrapper it
  compiles, which catches it in dev and CI, and a `$ref` or `allOf` contributes its evaluated
  properties, so there are no false positives. A field grown on a nested object still passes;
  closing that needs the keyword in every object subschema, a document rewrite.

## The request half

Since `DataAnnotationsSchemaTransformer` makes the annotations the published contract, the
binding gap is not cosmetic: the document would publish input constraints the API never
applies, and the generated Zod would enforce them on the client while the server did not.
`AddPlatformRequestValidation` closes it: the framework's validation filter throws
`BadRequestException.FromRequestValidation` through `RequestValidationProblemTranslator`
rather than writing RFC 9457 `ProblemDetails`
([why](../shared/errors.md#the-codes)), so the rejection is classified, logged and kept
out of Sentry the way every other 4xx is.

| What | Enforced |
| ---- | -------- |
| `[EmailAddress]`, `[AllowedValues]`, `[Range]`, `[StringLength]`, `[RegularExpression]`, `[MinLength]`/`[MaxLength]`, `[Url]` on a bound body | **yes**, including on nested objects; the error path comes back as `Inner.Email` |
| the CLR type of each property (a string where a number is published) | **yes**, by JSON binding, which throws a `BadHttpRequestException` |
| a `null` item in a list (`"loans":[null]`) | **yes**, by JSON binding: validation skips a null item, so `AddPlatformRequestValidation` adds a serializer modifier that refuses it |
| a body with one schema per kind (`category` on a loan): the discriminator anywhere in the object, a missing one a 400 rather than a 500, and a field the kind does not take refused | **yes**, by JSON binding: [schema emission](schema-emission.md#a-request-with-one-schema-per-kind-jsonpolymorphic) has the two serializer settings and the per-kind attribute |
| the document's `required` list | **no**; see below |
| cross-field rules (password match, at-least-one-key patch, enrichment JSON length) | **yes**, through `IValidatableObject.Validate` on the request DTO, which .NET 10's validation resolver calls |

None of these fails loudly:

- **A request DTO has to be `public`.** `AddValidation` is backed by a source generator that
  resolves only public types; an `internal` record is skipped with no diagnostic, so its
  annotations are published and enforced by nothing. This is the easiest way to lose the
  request half.
- **A `[JsonIgnore]` member is never validated, whatever its `Condition`.** The same generator
  skips it with no diagnostic, nested types included. So a response type that needs the
  attribute to omit a key is not reused as a request body: `POST /address/enrich` answers
  `EnrichedProperty`, and `POST /onboarding/create-account` binds `EnrichedPropertyInput`.
  Both inherit the other fields from `EnrichedPropertyFields`. The generator registers that
  base apart from its subtypes, and validation still applies its constraints to the subtype.
- **`required` in the document is not enforced by binding.** Binding leaves an absent property
  at its default, and DataAnnotations treat null as valid, so `{}` against a record with a
  non-nullable `string Email` answers 200. `[Required]` rejects an absent reference or
  `Nullable<T>` property and does **nothing** on a bare `bool` or `int`, where an absent value
  binds as `false` or `0`. The C# `required` modifier (or `[JsonRequired]`) is the fix there:
  System.Text.Json refuses the payload before validation, and the modifier is also what
  publishes the property as required. `RequestDtoContractTests` asserts the effect over every
  body type the application binds.
- **An enum is the wrong type for a route parameter.** Route binding is `Enum.TryParse` over
  **member names**, so on `PUT /person/consents/{type}` a `[JsonStringEnumMemberName]` enum
  refused `marketing_information` and accepted `MarketingInformation`, which no contract
  contains. A `string` narrowed with `[AllowedValues]` publishes the same values and is
  enforced by request validation.
- **The `AddValidation()` call has to live in the project that maps the endpoints**, because
  the generator walks that compilation. A test host in another assembly needs its own call for
  its own shapes, as `OpenApiProbeHost` makes.
- **`PlatformOpenApiStartup` sets the relaxed JSON encoder explicitly**, though the `JsonOptions`
  a bare `WebApplication.CreateBuilder` hands out already leave `Å`, `<`, `>` and `&` alone. The
  guarantee belongs to the application rather than to a framework default, and removing the
  line fails nothing, so a test on Danish output does not discriminate the setting.

**`details` carries CLR member names, not wire names.** A body that fails its DataAnnotations
answers **400** `bad_request` / `Request validation failed`, and its `details` is the
framework's map of member name to messages, `{"Email":["…"]}`, PascalCase where the wire is
camelCase. `apps/web` never reads `details`; anything that does has to expect the CLR spelling.
A body System.Text.Json refuses before validation is the exception: its key is the JSON path in
wire names, `{"$.loans[0].remainingDebt":["Required"]}` (`UnreadableBodyTests`).
`RequestContractTests` pins the request half against the probe shapes.
