# Schema emission: what a C# declaration publishes

The gap between how a DTO is written and what `openapi.json` says about it. Read this before declaring a request or response type —
the generated Zod is produced from that document, so a declaration that publishes a
weaker schema than it enforces, or a stronger one, is a silent contract break rather
than a compile error.

Producing and gating the document is [the contract pipeline](contract-pipeline.md);
enforcing what it says at runtime is [contract enforcement](contract-enforcement.md);
which doc comments reach it as a published `description` is
[published descriptions](published-descriptions.md).
Everything below holds for `Microsoft.AspNetCore.OpenApi` 10.0.11.

## Three serializer and schema settings, and why each is not optional

Each of these is a weakening that would be **invisible** in the generated Zod,
because the constraint would be absent rather than wrong.

| Setting | Without it | Where |
| ------- | ---------- | ----- |
| `JsonNumberHandling.Strict` | `JsonSerializerDefaults.Web` sets `AllowReadingFromString`, so every numeric property is emitted as `{"type":["integer","string"], "pattern":"^-?(?:0\|[1-9]\d*)$"}` — a money field that legally accepts a string | `PlatformOpenApiStartup` |
| `JsonStringEnumConverter` | An enum reaches the wire as its ordinal and its component is a bare `{"type":"integer"}` with no `enum` member, so the generated Zod is `z.number()` where every contract enum is a `z.enum([…])` over strings | `PlatformOpenApiStartup` |
| `DataAnnotationsSchemaTransformer` | `[EmailAddress]`, `[AllowedValues]`, the null-tolerant `[OptionalAllowedValues]` beside it and `[MaxDecimals]` are emitted as nothing at all | `OpenApi/Document/` |

The emitter **does** honour `[Url]`, `[RegularExpression]`, `[StringLength]`,
`[Range]`, `[MinLength]`/`[MaxLength]`, `Guid?` → `format: uuid` and `DateOnly?`
→ `format: date`, so those need no help. Nullables come out as
`"type": ["null","string"]` with `null` first, and a nullable `$ref` as `oneOf`
with a null member.

`[Url]` is what publishes `format: uri`, not the property's type. A `Uri`-typed property is the
obvious choice for a URL field and is wrong twice: `[Url]` validates only strings, so it fails
every request, and `System.Text.Json` accepts a relative URI where the contract's `z.url()`
refuses one.

`[StringLength(n)]` publishes `minLength: 0` alongside its `maxLength`, which no
Zod contract has. `[MaxLength(n)]` publishes the bound alone and is enforced the
same way, so it is the one to reach for where the contract has no minimum.

The emitter honours `[MinLength]` on a **query parameter** as it does on a body
property — `GET /address/search` publishes `{"minLength": 4, "type": "string"}` —
and `AddValidation` enforces it, so a three-character query is the same 400
`bad_request` envelope a body failure produces.

**`DataAnnotationsSchemaTransformer` reads parameters as well as body properties.**
`OpenApiSchemaTransformerContext` carries a `JsonPropertyInfo` for a
body property and an `ApiParameterDescription` for a route or query parameter, and
the attributes hang off `IParameterInfoParameterDescriptor.ParameterInfo` in the
second case. A property wins outright rather than falling through to the parameter:
both are populated while a body's nested schemas are transformed, so a fallback
would put the body parameter's attributes onto every property carrying none.

## `RespectNullableAnnotations`, the one setting that changes no bytes

The three above shape the published document. This one shapes only what the API
**accepts**, and `openapi.json` is byte-identical either way.

Off, which is the System.Text.Json default, an explicit `null` is written into a
non-nullable property regardless of its annotation. That is exactly the wrong
answer for the shape the contracts use most: an optional-but-not-nullable key is
declared non-nullable with a null-forgiving initializer, precisely so it publishes
as `.optional()` and not `.nullish()` — and then a payload null read as an absent
key and answered 200 where Zod's `.optional()` rejects it: `POST /otp/verify` alone
accepted `{"lead":null}`, `attribution: null` and `attribution: {"utmSource": null}` that way.

On, the read fails inside System.Text.Json and `PlatformExceptionHandler` answers
`400 bad_request` / `Request validation failed` — the same envelope every other body
failure carries. It is on, and was switched on early because every module added after
`otp` made the switch more expensive. Two consequences worth knowing:

- **The rejection happens before the validator, so its `details` is keyed by JSON path**
  (`{"$.first_name":["Invalid"]}`), not by member name. Status, code and message are the same as a
  validation failure's.
- **A `[Required]` whose only job was the null check is belt and braces.** It is still
  worth carrying, since it is what the emitter and the reader see, but it is not what
  rejects the null.

## `required` comes from the C# `required` modifier, not from nullability

That is what makes a `.partial()` request body and a nullable-but-present response body
both expressible. One class with six properties publishes:

| Declaration | Published type | In `required`? |
| ----------- | -------------- | -------------- |
| `public string A { get; set; } = null!;` | `"string"` | **no** |
| `public string? B { get; set; }` | `["null","string"]` | no |
| `public required string? C { get; set; }` | `["null","string"]` | **yes** |
| `public required string D { get; set; }` | `"string"` | yes |
| `public int? E { get; set; }` | `["null","integer"]` | no |
| `public required int? F { get; set; }` | `["null","integer"]` | yes |

What that table does **not** vary is `[Required]`: every `[Required]` in this solution
sits beside the C# `required` modifier, so no DTO here isolates the attribute's own
effect on the published `required` list, and the heading above is a contrast with
nullability rather than a claim that the modifier is the only spelling that could
produce one. Anyone who needs the answer has to probe it — the enforcement side, which
is separate, is in
[contract enforcement](contract-enforcement.md#the-request-half).

**A positional record is the other half of it.** Its constructor parameters are
published as required whatever their nullability. So:

- **A response DTO is a record.** A positional one makes every key required, which
  is what most Zod response objects say, and a nullable member stays nullable.
- **A request DTO is a class with settable properties.** Each is then optional
  unless it carries `required`, which is what a `.partial()` body says, and a
  non-nullable one is still published as `"string"` rather than as nullable.

The `person` module is written that way. `RequestDtoContractTests` holds the
required half of it and `ResponseDtoContractTests` holds the response half: every
response component's `required` list has to be exactly the properties its DTO
always writes. Both directions, because the exemption below is what makes a subset
check useless — a key the DTO may omit and the document calls required is the same
defect pointing the other way. The response half needs its own guard: rewriting a
response as a class with `init` properties builds at 0 warnings, passes every other
test, and drops the whole `required` array, after which orval makes every key
`.optional()`. The drift gate does not catch that for a *new* module, because the weak
document is what gets committed the first time.

**A response whose contract has a genuinely optional key cannot be positional, and
`address` is the first one.** `enrichedPropertySchema` has two `.optional()` members,
`estimatedValueSignal` and `enrichmentData`, among seven required ones, and a constructor
parameter is published as required whatever it is. Two of the three rows point the other way from the obvious move:

| Declaration | Published | In `required`? | On the wire when null |
| ----------- | --------- | -------------- | --------------------- |
| body property, `required string A { get; init; }` | `"string"` | **yes** | — |
| body property, `string B { get; init; } = null!;` | `"string"` | no | `"b": null` |
| the same plus `[JsonIgnore(Condition = WhenWritingNull)]` | `"string"` | no | **absent** |
| `string? C { get; init; }` | `["null","string"]` | no | `"c": null` |

So a record with `required` properties expresses both halves, and the third row is
what makes an absent key absent rather than null — which is what `.optional()`
means and what a nullable member gets wrong twice over. A body-declared property on
a positional record works identically, and `[JsonPropertyOrder]` moves it, but a
record whose members are all properties keeps declaration order without either.

A base class is flattened: each subtype's component lists the inherited properties
with their constraints and descriptions, and the base publishes no component unless it is
[polymorphic](#a-request-with-one-schema-per-kind-jsonpolymorphic). The
serializer writes a subtype's own members first, so an order has to be set wherever that
is wrong, and the bases that set it do so in two ways:

| Base | Subtypes | Order set on |
| ---- | -------- | ------------ |
| `EnrichedPropertyFields` | `EnrichedProperty`, `EnrichedPropertyInput` | the subtypes' own members, `[JsonPropertyOrder(1)]`, so they follow the base's |
| `RefinancingCalculatorFields` | `RefinancingCalculatorRequest`, `CalculateRefinancingRequest` | `propertyValue` and `valueSource` in the base, `[JsonPropertyOrder(-1)]`, so the signed-in subtype's `zipCode`, which carries none, lands after them and before `loans`. The onboarding subtype's members carry `[JsonPropertyOrder(1)]` |
| `LoanInput` | the six loan kinds, the home loans through `HomeLoanInput` and the others through `StatedPaymentLoanInput` | the fields every kind takes in the base, `[JsonPropertyOrder(-1)]`, so they lead each kind's own. `Mortgage`'s own members carry `[JsonPropertyOrder(1)]`, so they follow the fields every home loan takes |

Putting `(1)` on `RefinancingCalculatorRequest.ZipCode` would move it after `loans` and
reorder the signed-in schema with no failure. A record cannot inherit from a class, so the
enrich response is a class, and its `required` modifiers keep the `required` list.

Two further shapes. `IReadOnlyDictionary<string, JsonElement>`
and `IReadOnlyDictionary<string, object>` both publish as a bare
`{"type":"object"}`, which orval turns into `zod.looseObject({})` — the counterpart
of `z.record(z.string(), z.unknown())`. **`JsonObject` does not**: a `JsonObject`
property on a response DTO publishes as
`{"$ref":"#/components/schemas/JsonObject"}` against a new `JsonObject` component of
`{"type":"object"}`. The emitter hoists it and every site `$ref`s it, which puts a
framework type name in the published contract.

## A request with one schema per kind: `[JsonPolymorphic]`

`LoanInput` is abstract, with `[JsonPolymorphic]` and one `[JsonDerivedType]` per loan kind,
discriminated on `category`. The emitter publishes it as `anyOf` over one component per kind
plus a `discriminator` mapping, and requires `category` there. Each kind's component carries
`category` as a single-member `enum`. A kind's component is named for the base's id followed by
its class name, so the classes are named for what reads well after `LoanInput`: `Mortgage`
publishes `LoanInputMortgage`. An abstract class between them, such as `HomeLoanInput`, is
flattened like any base.

The build passes without any one of these three, and the API then answers some body with a
status the contract does not describe:

| What | Without it | Where |
| ---- | ---------- | ----- |
| `AllowOutOfOrderMetadataProperties` | a body whose `category` is not its first key is a 400, though JSON gives an object's keys no order | `PlatformRequestValidationStartup` |
| a type-info modifier that makes creating an abstract polymorphic type throw `JsonException` | a body with no `category` falls back to the abstract base, whose creation throws `NotSupportedException`: a 500 | `PlatformRequestValidationStartup` |
| `[JsonUnmappedMemberHandling(Disallow)]` on each kind | a field only another kind takes is dropped and the body answers 200. The attribute is not inherited, so the base cannot carry it | each kind's class |

The third also publishes `additionalProperties: false` on each kind. Request validation
reaches each kind's own attributes, and `IValidatableObject` on the request sees the list as
`LoanInput`.

On the client side, `generateDiscriminatedUnion: true` in `orval.config.ts` makes the base
`zod.discriminatedUnion('category', …)` rather than `zod.union`, so a failed parse reports the
issues of the kind it names rather than one `invalid_union` holding every kind's.
`overlay-pattern.test.ts` pins the option on the fixture's `FixtureShape`.

## A rule with no keyword: the per-category loan limits

JSON Schema has no keyword for a per-category count, so `LoanLimitsSchemaTransformer`
publishes `LoanFieldRules.MaxLoansByCategory` as the vendor extension `x-max-loans-per-category`
on every request property typed `IReadOnlyList<LoanInput>`, sorted by category so the document's
bytes do not depend on the frozen dictionary's order. No validator reads an `x-` key, so
`IValidatableObject.Validate` still enforces the table; the extension only lets
`packages/api-contracts` generate the client's copy from it.

## A literal is a single-member `enum`, not a `const`

`OpenApiSchema.Const` is typed `string` in Microsoft.OpenApi 2.7.5 and always
serializes as a JSON string, so `[AllowedValues(true)]` would come out as
`{"const":"true","type":"boolean"}` — a schema no boolean satisfies. `Enum` is a
`JsonNode` list and keeps the JSON type.

No enum naming policy is imposed. The contracts use both `fast` and
`raadtilbolig` spellings, which no single policy produces, so a DTO declares its
wire values with `[JsonStringEnumMemberName]`.

## `[Required]` trims a string before it tests it

`RequiredAttribute.IsValid` calls `value.Trim().Length != 0` for a string unless
`AllowEmptyStrings` is set, so on `POST /address/enrich` a plain `[Required]` refuses
`{"slug":"   "}` with `400 bad_request` / **`Request validation failed`**.

That is the wrong layer for the decision. `z.string().min(1)` does not trim, so a
contract field with a minimum length and no `.trim()` says *reject empty, and let
whitespace reach the service* — which is where the domain's own message
(`slug is required`) comes from. The pair that expresses it is
`[Required(AllowEmptyStrings = true)]` plus `[MinLength(1)]`: the minimum rejects
`""`, and whitespace travels. The attribute's own null check is then belt and braces
rather than the thing that matters — see
[`RespectNullableAnnotations`](#respectnullableannotations-the-one-setting-that-changes-no-bytes)
above, which is what refuses the null first.

Where the contract field *does* carry `.trim()` — `personInputFieldSchemas`,
`danishPhoneSchema` — the DTO trims in its setter and a plain `[Required]` is then
correct, because both sides trim.

## `[AllowedValues]` rejects null, which makes it unusable on an optional enum

It is the one validation attribute that behaves this way: `AllowedValuesAttribute.IsValid`
answers `Values.Contains(value)`, so a **null** is invalid unless null is one of
the named values. Almost every other attribute — `[Range]`, `[MinLength]`,
`[RegularExpression]`, `[Url]` — treats null as valid and leaves the presence
question to `[Required]`.

That matters wherever a contract enum is `.optional()`. The shape those fields
use is a non-nullable property with a null-forgiving initializer, so an absent
key leaves the CLR value null — and `[AllowedValues]` then answers
`400 Request validation failed` to a body the contract accepts. The optional ones today are
`variableSubtype` on `LoanInput`'s `Mortgage`, and
`estimatedValueSignal` and `estimatedValueSource` in `enrichedPropertyInputSchema`.

`OptionalAllowedValuesAttribute` is the answer, and it exists rather than an
override because `AllowedValuesAttribute` is `sealed`. It tolerates null,
`DataAnnotationsSchemaTransformer` publishes it as the same single JSON `enum` with
no null member, and an explicit `"variableSubtype": null` is still a 400 — that one is
refused by `RespectNullableAnnotations` before validation runs. So the document
says `.optional()` and the API enforces `.optional()`.

## A decimal field's `[Range]` comes with `[MaxDecimals]`

A decimal field takes the double overload, `[Range(0d, …)]`, beside `[MaxDecimals]`: two places on an
amount, four on an interest rate, the scale each has in the database. The pair is exact for a value
written with at most that many decimals, as `MaxDecimalsAttribute`'s summary says. A maximum sent with 17
or more trailing zeros can convert to a double past it and be refused. `DataAnnotationsSchemaTransformer`
publishes the attribute as `multipleOf`, `0.01` for two places.

A response field whose value a request field writes, or a client sends back into one, carries that request field's
limit, and both name the same constant: `DanishKroner.Decimals` or `InterestRates.Decimals`. On a response the
attribute refuses nothing at runtime; `ResponseContractTests` and the non-Production response middleware enforce the
published `multipleOf` ([contract enforcement](contract-enforcement.md#the-response-half)).

## The two shared boundary primitives, and why each needs two attributes

`Core/Contracts/DanishPhone.cs` and `Core/Contracts/Email.cs` hold one `const` each.
Both are patterns a client and this API have to agree on exactly, and in both cases
the obvious single attribute publishes a weaker contract than the Zod half enforces.

**`[EmailAddress]` alone is not the email contract.** The attribute's whole check is
that the value carries exactly one `@` which is neither first nor last, so it accepts
`a@b` and `a@b.dk.` — both of which `z.email()` rejects. Left at that, the document
publishes `format: email`, orval turns it into `zod.email()`, and **the generated
client is stricter than the server it was generated from**: the same silent split
`DataAnnotationsSchemaTransformer` exists to prevent, pointing the other way. So a
request DTO carries **both** attributes — `[EmailAddress]`, which is what puts
`format: email` in the document, and `[RegularExpression(Email.Pattern)]`, which is
what makes the server as strict as the contract. The emitter publishes the pattern
too, so both constraints reach the generated client as the pair they are.

**`DanishPhone.E164Pattern` is strict E.164 for a Danish subscriber number**: `+45`
followed by eight ASCII digits (`[0-9]`, so Unicode digits are refused) whose first is 2-9, because the Danish numbering plan
reserves the `0x` and `1x` prefixes. One canonical format, so the API can forward the
value to the SMS provider verbatim.

Both patterns are anchored at both ends. `[RegularExpression]` requires the match to
span the whole value regardless, so the anchors are not what makes the attribute
strict — but they are what keeps a trailing newline a rejection on both sides, where
.NET's `$` is laxer than JavaScript's, and they let each constant be read as the same
expression the other language declares.

**Both are pinned across languages, and the two pins are not the same shape.** The
phone pattern has a TypeScript source to compare against, so
`CrossLanguageContractTests` reads `packages/api-contracts/shared/phone.ts` and
additionally runs both sides over the case list `phone.test.ts` fixes. The email
pattern has none — the contract is `z.email()`, whose expression lives in Zod's own
source — so the same suite reads *that* source instead, which is what makes a Zod
upgrade that changes the expression fail here rather than splitting the two halves
apart quietly. This is the one case where naming the other language is the point: the
constants are deliberately frozen copies, and the test is what says so.

**Zod trims before it applies a regex**: `" +4522334455 "` parses under
`danishPhoneSchema` and yields the trimmed value. A request DTO carrying
this pattern therefore has to trim in its setter, as
[`[Required]` trims a string before it tests it](#required-trims-a-string-before-it-tests-it)
above describes for the fields that do — otherwise a padded number the contract
accepts is refused by the API.

`normalizeDanishPhone` in `packages/api-contracts` has deliberately **no** counterpart
here. It converts national and `0045` forms to canonical E.164 before submission, and
its only caller is `apps/web`'s contact form; nothing server-side has ever needed it,
so a C# copy would be unreachable code.

## The shared-enum `null` defect, and why it needs a *document* transformer

The emitter hoists every enum into `components.schemas` and reuses the one
component at every site. When the **first** site it processes is nullable, the
null lands in the shared component, and every later non-nullable `$ref` to it
then accepts a value it must never accept. A record whose non-nullable property is
declared first comes out clean, and swapping the two declarations
pollutes the component — so the defect is **declaration-order dependent**, which is
worse than it first looks.

Stripping it in the schema transformer **does not work**: at schema-transformer time the
enum schema is still clean, because the null is injected
afterwards while the document is assembled. `SharedEnumNullDocumentTransformer` is
therefore an `IOpenApiDocumentTransformer`. Nullability is already carried at the use
site by the `oneOf` wrapper, so nothing is lost.
