# Bruno collection sync

The `api-bruno-sync` skill is the short checklist; this page holds the details.

The repo ships a checked-in [Bruno](https://www.usebruno.com/) collection at
`apps/api/bruno/`, so engineers can poke the API by hand and share repros. Bruno stores
each request as a plain-text `.bru` file, so the collection lives in git and diffs
cleanly. It is a **third representation** of every public endpoint, alongside the
endpoint definition and the contract. The rule mirrors the contract rule in the root
`AGENTS.md`:

> A change that adds/changes an endpoint touches: the API module + its contract +
> (usually) the consuming client — **in one PR**.

…and now also: **the Bruno collection, in the same PR.** If it's not in Bruno, it's not
done.

## The collection

|  | `apps/api/bruno/` |
| --- | --- |
| Backend | .NET 10 / C# |
| Host | `http://localhost:4001` — the host mounts at the root |
| Covers | the whole product surface |
| Path source of truth | `apps/api/openapi.json`, the document the build commits |
| Body source of truth | the request DTO in `Api/Modules/<Module>/`, as published in `openapi.json` |
| Auth source of truth | the guard metadata on the endpoint |

## Collection layout

```
<collection>/
  bruno.json              # collection manifest (name, version) — rarely changes
  collection.bru          # collection-level Bearer auth (token: {{accessToken}}) + docs
  environments/
    Local.bru             # baseUrl + the vars:secret list
  Health.bru              # a top-level request
  <Module>/               folder.bru + one .bru per request
```

- One request = one `.bru` file. The file lives in the folder for its module.
- A folder is just a directory; its `folder.bru` only carries `meta { name, seq }`.
- `meta { seq }` in each request controls sort order within its folder.
- One folder per module. **Read the directory rather than any list in prose** — every
  written list of these folders in this repo has been wrong at least once.
- `apps/api/bruno/README.md` and its `collection.bru` docs block carry the collection's
  own prose. **Both go stale as endpoints change** — a docs block still describing a
  module as unported is a finding.

## What change → what Bruno edit

| Change to the HTTP surface | Edit in the collection |
| --- | --- |
| New endpoint | Add a new `<Name>.bru` under the matching folder. Set `meta`, the verb block (method/url/body/auth), `headers`, and `body:json`. |
| Renamed path | Update the `url:` line in the verb block of that request. |
| HTTP method changed | Change the verb block name (`get`/`post`/`put`/`patch`/`delete`). |
| Request body schema changed | Update the `body:json { … }` block (JSON) or `body:multipart-form { … }` (multipart) to match. Field names must match the contract exactly. |
| Response shape changed and a `script:post-response` reads from it | Update the script (e.g. Login reads `session.accessToken` / `session.refreshToken`). |
| Endpoint changed from public to authed (or back) | Flip the `auth:` key in the verb block: `auth: none` for public, `auth: inherit` for authed (inherits the collection Bearer). |
| Endpoint removed | Delete the `.bru` file. Don't leave a 410'd ghost. |
| Whole new module mounted | Add a new folder dir with a `folder.bru` (`meta { name, seq }`) and put the module's requests inside it. |
| A guard added or removed | Flip `auth:`, and say in the request's `docs` block what else the guard needs — a phone-verified proof cookie, or a service token of a named purpose. `auth: inherit` only carries the Bearer. |

## How to write a `.bru` request

> For the full `.bru` DSL — every block, the scripting API (`req`/`res`/`bru`),
> environments, auth modes, dynamic variables, and Chai tests — see
> [`reference.md`](../../.agents/skills/api-bruno-sync/reference.md) in the skill folder. The essentials are below.

Bruno's `.bru` is a simple block DSL. A typical JSON request:

```
meta {
  name: Update email
  type: http
  seq: 9
}

patch {
  url: {{baseUrl}}/auth/email
  body: json
  auth: inherit
}

headers {
  Content-Type: application/json
}

body:json {
  {
    "email": "new-email@example.com"
  }
}
```

Rules and gotchas:

- **Verb block** is named after the method (`get`/`post`/`put`/`patch`/`delete`)
  and holds three keys: `url`, `body`, `auth`.
- **`body:`** value is `none` (GET/no body), `json`, or `multipartForm`. It must
  match the block you provide: `body: json` ⇄ `body:json { … }`,
  `body: multipartForm` ⇄ `body:multipart-form { … }`.
- **`auth:`** is `none` for public routes and `inherit` for authed routes (which
  pick up the collection-level Bearer from `collection.bru`). Don't add an
  `Authorization` header by hand and don't redefine bearer per request.
- **`url:`** uses `{{baseUrl}}` + the path. Copy the path from `openapi.json` — don't
  invent it. **`{{baseUrl}}` is a bare host** (`http://localhost:4001`) and the host
  mounts at the root, so a request line is `{{baseUrl}}` + the path exactly as published.
- **`headers`** is a dictionary block (`Key: value` lines). Add
  `Content-Type: application/json` for JSON bodies.
- **Multipart**: use `body: multipartForm` + a `body:multipart-form { … }` block.
  A file field is written `fieldName: @file(/absolute/path/to/file)`; the field
  name must match the contract's `*_FILE_FIELD` constant.
- **Login's `script:post-response`** writes `session.accessToken` /
  `session.refreshToken` to the environment via `bru.setEnvVar(...)`, reading the
  body with `res.getBody()`. If you change the auth session shape in
  the `AuthSession` response in `apps/api/openapi.json`, update that script.
- **`environments/Local.bru`** only changes when you introduce a **new** variable
  used across requests (rare). Non-secret defaults go in the `vars { }` block;
  sensitive names go in `vars:secret [ … ]`. Bruno never writes secret _values_
  to the `.bru` file, so don't paste real secrets — list the name in
  `vars:secret` and leave the value to each dev's local store.

## Where the wire shape lives (sources of truth)

- **Paths, methods, bodies and responses**: `apps/api/openapi.json`. It is written by
  `dotnet build` and committed, and a spec change is a gated diff — so it is the one
  artefact that cannot disagree with the running host. Read it rather than the C#.
- **The hand-written half**: the endpoint file
  `apps/api/src/FinoboPlatform.Api/Modules/<Module>/<Module>Endpoints.cs` and its
  request DTOs. A request DTO must be `public` or the validation source generator
  skips it silently, so what `openapi.json` publishes is the thing to trust.
- **Auth requirement**: the guard metadata on the endpoint — `.RequireAuth()`,
  `.RequirePhoneVerifiedProof()`, `.RequireServiceToken(purpose)`. Guards are metadata
  enforced before model binding, so **401 precedes 400**: a request with a bad body and
  no token answers 401, and a `.bru` that expects 400 there is testing the wrong thing.
- **Generated route constants are not a second source.**
  `packages/api-contracts/generated/routes.ts` is derived from `openapi.json` by the
  emitter, so it agrees by construction. Never hand-edit it to match a `.bru`.

## Listing what's in a collection now

`.bru` files are plain text — `rg` over them to audit the surface:

```bash
# Every request's method + URL:
rg -N --no-heading -g '*.bru' '^\s*(get|post|put|patch|delete)\s*\{|^\s*url:' apps/api/bruno
```

Better than reading it by eye: check the collection against the contract — every path
the document publishes:

```bash
# from the repo root
python3 -c "import json;d=json.load(open('apps/api/openapi.json'));[print(m.upper(),p) for p,o in sorted(d['paths'].items()) for m in o]"
```

Or just open the directory in the Bruno app. Each request has a single `url:` line.

## Pre-finalize checklist

Before declaring an endpoint task complete, confirm **all** of the following.

1. **Contract updated** — `dotnet build` has been run from `apps/api` and the resulting
   `apps/api/openapi.json` is **committed**. An uncommitted rewrite fails CI.
2. **Endpoint updated** — it carries an explicit `operationId` and tag, its request DTO
   is `public` (or the validation source generator skips it silently), and its response
   is covered by the contract tests. ASP.NET Core validates no response for free.
3. **Bruno collection updated** — the matching `apps/api/bruno/**/<Name>.bru` exists
   with the right method (verb block), `url`, `headers`, `body`, and `auth` flag.
4. **`body:`/`auth:` consistent** — the verb block's `body:` value matches the body
   block present (or `none`), and `auth:` is `none` (public) vs `inherit` (authed) per
   the endpoint's guard. Any guard beyond the Bearer is named in the request's `docs`.
5. **Paths match what the host mounts** — the set of `METHOD url` across the `.bru`
   files matches `openapi.json`. `BrunoCollectionTests` in `FinoboPlatform.ContractTests`
   fails on an operation without a request or a request without an operation, leaving out
   stubs (summary `Stub:`).
6. **No real secrets** committed — new shared variables are listed in `vars:secret`
   (no values) in `environments/Local.bru`.
7. **Tests still pass** — `dotnet test FinoboPlatform.slnx` **run from `apps/api`**
   (from the repo root `global.json` is never found and the run fails for an unrelated
   reason), and `pnpm test` from the root if the contract package changed.

If any item fails, the task is not done — fix it before reporting back to the user.
