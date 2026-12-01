# `.bru` reference — Bruno DSL for the Finobo API collection

Full reference for the Bruno `.bru` language, for authoring/editing requests in
`apps/api/bruno/`. `SKILL.md` is the source of truth for **when** and **what** to
edit (the contract↔route↔Bruno sync rule + checklist); this file is the **how**
of the `.bru` syntax.

> Distilled and adapted from Bruno's official AI-assistant context
> ([`bruno-collections/ai-assistant-prompts`](https://github.com/bruno-collections/ai-assistant-prompts),
> MIT) and the [Bruno docs](https://docs.usebruno.com/). Trimmed to what this repo
> uses; blocks we don't use yet are marked _(available, unused here)_ so you know
> they exist without inventing them into our collection.

## Collection on disk

```
apps/api/bruno/
├── bruno.json              # collection manifest
├── collection.bru          # collection-level auth + docs
├── environments/
│   └── Local.bru           # variables (baseUrl) + vars:secret list
├── Health.bru              # a top-level request
├── Auth/
│   ├── folder.bru          # folder name + sort order
│   └── Login.bru           # one request = one file
├── Profile/ …
└── Dashboard/ …
```

One request = one `.bru` file. Folders are directories; `folder.bru` only carries
`meta { name, seq }`. Each request's `meta { seq }` sets its order within the folder.

## Request anatomy

A request `.bru` is a set of named blocks. Order is conventional, not enforced:

```
meta {
  name: Create User
  type: http          # http | graphql (we only use http)
  seq: 1              # sort order within the folder
}

post {                # block name = HTTP method: get|post|put|patch|delete
  url: {{baseUrl}}/api/users
  body: json          # none | json | multipartForm | text | xml | formUrlEncoded
  auth: inherit       # inherit (use collection Bearer) | none (public)
}

headers {
  Content-Type: application/json
}

body:json {
  {
    "email": "{{userEmail}}"
  }
}

script:post-response {
  // see scripting below
}
```

Rules:

- The **verb block** (`get`/`post`/…) holds exactly `url`, `body`, `auth`.
- **`body:` must match the body block you provide** — `body: json` ⇄ `body:json { }`,
  `body: multipartForm` ⇄ `body:multipart-form { }`, `body: none` ⇒ no body block.
- **`auth:`** is `none` for public routes and `inherit` for authed routes (which
  pick up the collection-level Bearer). Don't redefine bearer per request and don't
  hand-add an `Authorization` header.
- **`url:`** is `{{baseUrl}}` + the contract path — copy the path from the `*_ROUTE`
  constant, never invent it.
- Reference variables anywhere with `{{name}}`.

## Body blocks

```
body:json {
  {
    "email": "{{userEmail}}",
    "password": "{{userPassword}}"
  }
}
```

Multipart, with a file field (the field name must match the contract's
`*_FILE_FIELD` constant):

```
body:multipart-form {
  avatar: @file(/absolute/path/to/avatar.png)
  someTextField: value
  ~disabledField: value          # a leading ~ disables an entry
}
```

## Auth blocks

Collection-level Bearer lives in `collection.bru`:

```
auth {
  mode: bearer
}

auth:bearer {
  token: {{accessToken}}
}
```

Other modes exist _(available, unused here)_: `auth:basic { username / password }`,
`auth:apikey { key / value }`, plus `oauth2`, `awsv4`, `digest`, `ntlm`. We only use
collection Bearer + per-request `auth: none`/`inherit`.

## Environments

`environments/<Name>.bru`:

```
vars {
  baseUrl: http://localhost:4001
  userEmail:
}

vars:secret [
  userPassword,
  accessToken,
  refreshToken
]
```

- Plain `vars` values **are** committed to git (non-secret defaults like `baseUrl`).
- Names in `vars:secret` are committed, but **Bruno never writes their values to the
  file** — they live in each dev's local store. Never paste a real secret into a
  `.bru` file.
- An environment only resolves once selected in Bruno's top-right env picker.

## Collection manifest (`bruno.json`)

```json
{
  "version": "1",
  "name": "Finobo API",
  "type": "collection",
  "ignore": ["node_modules", ".git"]
}
```

Bruno also supports `proxy`, `scripts.moduleWhitelist`, `clientCertificates`, etc.
_(available, unused here)_ — add only when a real need appears.

## Scripting

JavaScript runs in `script:pre-request` and `script:post-response` blocks. Our
Login request uses post-response to capture the session:

```
script:post-response {
  const json = res.getBody();
  if (json && json.session) {
    bru.setEnvVar('accessToken', json.session.accessToken);
    bru.setEnvVar('refreshToken', json.session.refreshToken);
  }
}
```

### `res` (post-response, tests)
- `res.status` · `res.statusText` · `res.headers` · `res.responseTime`
- `res.body` — parsed JSON object (or string for non-JSON)
- `res.getBody()` · `res.getStatus()` · `res.getHeader(name)`

### `req` (pre-request, tests)
- `req.getUrl()` / `req.setUrl()` · `req.getMethod()` / `req.setMethod()`
- `req.getHeader(n)` / `req.setHeader(n,v)` · `req.getBody()` / `req.setBody()`
- `req.setTimeout(ms)` · `req.getAuthMode()` · `req.getName()` · `req.getTags()`

### `bru` (runtime + flow)
- **Env vars:** `bru.setEnvVar(key, value)` · `bru.getEnvVar(key)` — use these for
  values that belong to the environment (what Login does).
- **Runtime vars:** `bru.setVar(key, value)` · `bru.getVar(key)` — ephemeral,
  shared across requests within a run.
- `bru.getProcessEnv(key)` · `bru.interpolate(str)` · `bru.sleep(ms)`
- **Chaining:** `bru.setNextRequest(name)` · `bru.runner.skipRequest()`

## Tests _(available, unused here)_

Bruno ships a Chai.js `tests` block. We validate request/response shape in the API
layer (Zod contracts) rather than in Bruno, so the collection has no `tests` blocks
today. If you add smoke tests later, the shape is:

```
tests {
  test("Status code is 200", function() {
    expect(res.status).to.equal(200);
  });
}
```

## Dynamic variables _(available, unused here)_

Inline random data generators: `{{$guid}}`, `{{$randomEmail}}`, `{{$randomFullName}}`,
`{{$timestamp}}`, `{{$isoTimestamp}}`, `{{$randomInt}}`, etc. Handy for throwaway
test payloads; prefer explicit env vars for anything you want to reuse.

## Finobo conventions (the important part)

The DSL above is generic Bruno. What's specific to this repo lives in `SKILL.md`:
the **one-PR sync rule** (contract + route + Bruno together), the sources of truth
(the `*_ROUTE` constants and Zod schemas in `packages/api-contracts/generated/`), the
`requireAuth` ⇒ `auth: inherit` mapping, and the pre-finalize checklist. Read that
before adding or changing a request.
