---
name: diagrams
description: Mermaid conventions for every diagram in the repo. Use when adding, editing or reviewing a diagram in a doc, AGENTS.md or README, or converting ASCII art.
---

# diagrams — Finobo monorepo diagram conventions

## When to use

- Also when the user mentions a diagram, chart, flow, sequence diagram, topology picture or state machine, or asks to convert an ASCII drawing — even if they don't say "Mermaid".
- TRIGGER when: adding or editing a diagram in any `.md` under `docs/`, an `AGENTS.md`, or a per-app README; converting an ASCII drawing to a real diagram; reviewing a doc PR that introduces a diagram; replacing an existing diagram block (even minor edits).
- SKIP: directory-tree listings (these stay as ASCII text in fenced code blocks — they're not diagrams), inline tables, plain bullet lists, code samples.

Every diagram in this repo is a Mermaid block — whether it's about the platform (the `apps/web` ↔ `apps/api` ↔ Postgres request path) or shared packages. ASCII box-and-arrow drawings are out: they don't scale, don't render in dashboards, are hard to edit, and drift visually between docs.

## Fences — triple-backtick ` ```mermaid `

Use the GitHub-native triple-backtick fence:

````
```mermaid
flowchart LR
    A --> B
```
````

Why this form and not `:::mermaid`: this repo's docs are read on github.com, which renders ` ```mermaid ` natively but treats `:::mermaid` as inert text. There is no static-site renderer (MkDocs, Docusaurus, Pandoc) in the repo that would interpret the colon-fence admonition form. If you ever see a `:::mermaid` block in a doc, convert it — the diagram is silently broken there.

## Choosing the diagram type

Pick the type that matches the _thing_ you're describing, not the one you happen to remember.

| What you're showing                                             | Mermaid type                                               | Use when                                                                      |
| --------------------------------------------------------------- | ---------------------------------------------------------- | ----------------------------------------------------------------------------- |
| Components and how they're wired (boxes, arrows, no time order) | `flowchart LR` (left→right) or `flowchart TB` (top→bottom) | Runtime topology, dev/prod deployment shapes, "X talks to Y" pictures         |
| A request hopping between processes over time                   | `sequenceDiagram`                                          | API call paths, message exchanges, anything where the order of arrows matters |
| A state machine                                                 | `stateDiagram-v2`                                          | Deal-stage progressions, lifecycle of an entity with explicit transitions     |
| Steps a person follows                                          | `flowchart TD` (top→down)                                  | Onboarding/login flows, decision branches with conditions                     |
| Entities and relationships                                      | `erDiagram`                                                | Database schemas, or "who owns what" across Postgres / HubSpot / Entra        |
| Schedule / milestones                                           | `gantt`                                                    | Roadmap visualizations with calendar time                                     |
| Pie of distribution                                             | `pie`                                                      | Rare; only when the numeric split is the point                                |

Default to `flowchart LR` for topology and `sequenceDiagram` for request/message flows — those two cover ~80% of the diagrams in this repo.

## Structural conventions

Follow these every time so diagrams across docs look like they came from the same place.

### Direction

- `flowchart LR` for topology (left→right reads like a request flow).
- `flowchart TD` for step-by-step user-facing flows (onboarding, login).
- `flowchart TB` only when LR would force wrapping that hurts readability.

### Node IDs vs labels

- Use **short, descriptive IDs** (`Web`, `API`, `DB`, `HS`, `Browser`). They never appear visually — they're the variable name in the diagram source.
- Put the **human label** in `[" … "]` brackets. Multi-line labels use `<br/>` inside the quoted label.
- Reuse the same ID for the same component across diagrams in the same doc (e.g. `API` always means `apps/api`).

````
```mermaid
flowchart LR
    Browser -- "server functions" --> Web["apps/web<br/>TanStack Start (httpOnly session)"]
    Web -- "@finobo/api-contracts" --> API["apps/api<br/>.NET 10"]
    API --> DB[("Postgres<br/>RLS")]
    API -.-> Entra["Entra External ID"]
```
````

### Shapes

| Shape        | Use for                                                                                                                    |
| ------------ | -------------------------------------------------------------------------------------------------------------------------- |
| `["text"]`   | Default — services, components, steps                                                                                      |
| `(("text"))` | Start/end nodes in `flowchart TD` user flows                                                                               |
| `[("text")]` | Databases (cylinder)                                                                                                       |
| `{"text"}`   | Decision nodes (diamond) in `flowchart TD`                                                                                 |
| `[/"text"/]` | External system you don't own (HubSpot, Entra External ID) — optional; the dotted-arrow convention below is usually enough |

Don't over-use shapes. A `flowchart LR` of mostly default boxes is easier to scan than one with five competing shapes.

### Arrows

- `-->` solid arrow: synchronous call, primary request path.
- `-- "label" -->` add a label only when it adds information (HTTP method, endpoint, header). No label is better than `"calls"`.
- `-.->` dotted arrow: out-of-band, asynchronous, or external dependency (token refresh, webhook callback, analytics events to PostHog).
- `<-->` bidirectional only when both directions are part of the steady state. Otherwise draw two arrows. Mermaid also renders bidirectional arrows less cleanly than two unidirectional ones, so the bar is high.

### Labels inside `["..."]` and on arrows

- Use the actual `<` / `>` signs in labels (e.g. a generic like `<Suspense>`). Mermaid can read a raw `<` as the start of an HTML tag, so wrap any label that contains them in double quotes — `["uses <Suspense>"]` — and Mermaid treats the content as literal text. No HTML entities needed.
- Use `<br/>` for line breaks in node labels.
- Keep labels short. If a label needs three lines, consider whether it should be a separate paragraph below the diagram instead.

### Sequence diagrams

- Always include `autonumber` so steps can be referenced in surrounding prose ("step 4 fails when…").
- Participants get short labels: `participant A as apps/api`.
- `->>` is request, `-->>` is response. Don't mix conventions across a single diagram.
- Annotate self-calls with `A->>A: …` for internal work (verify session, validate contract).
- Group related steps with `Note over` or `Note right of` only when prose can't carry it.

````
```mermaid
sequenceDiagram
    autonumber
    participant B as Browser
    participant W as apps/web
    participant A as apps/api
    participant D as Postgres
    B->>W: submit form (server function)
    W->>W: verifySession() + Zod parse
    W->>A: apiFetch PUT /profile<br/>Authorization: Bearer <token>
    A->>D: update row under RLS
    D-->>A: row
    A-->>W: 200 (contract type)
    W-->>B: revalidated UI
```
````

### Naming consistency across the repo

Reuse these labels everywhere a diagram refers to one of these things. Don't invent new names per doc.

| Component                              | Label                       |
| -------------------------------------- | --------------------------- |
| The .NET API (only database accessor)  | `apps/api`                  |
| The TanStack Start customer app        | `apps/web`                  |
| Shared typed contracts                 | `@finobo/api-contracts`     |
| Azure Database for PostgreSQL          | `Postgres` (cylinder shape) |
| Microsoft Entra External ID (identity) | `Entra External ID`         |
| HubSpot CRM                            | `HubSpot`                   |
| The user-facing browser                | `Browser`                   |

## Where diagrams belong

- **Top-level docs** under `docs/*.md` get repo-wide topology and shared sequences (architecture, auth).
- **Area docs** (`docs/api/` for the backend, or an app's or package's `README.md`) get that area's request/response sequences, onboarding/login flow charts, and state machines.
- **Don't repeat a diagram across docs.** If two docs need the same picture, the diagram lives in the higher-level doc and the other links to it.

## Directory trees are not diagrams

File-tree listings (e.g. in a dev-setup or solution-structure doc) stay as plain text inside ` ``` ` blocks. They are listings, not diagrams; they don't render usefully as Mermaid.

## Pre-finalize checklist

Before reporting a docs task complete, for every diagram you added or touched:

- [ ] Uses triple-backtick ` ```mermaid ` … ` ``` ` fences (the form github.com renders — not `:::mermaid`, which renders as inert text on GitHub).
- [ ] Mermaid type matches the kind of information shown (topology → `flowchart LR`; request flow → `sequenceDiagram`; user steps → `flowchart TD`).
- [ ] Node IDs are short and reused consistently within the doc.
- [ ] Labels use `<br/>` for line breaks; any label containing `<` / `>` is wrapped in double quotes.
- [ ] Component names match the table above (no ad-hoc renaming of `apps/api` etc.).
- [ ] Sequence diagrams include `autonumber`.
- [ ] No bidirectional `<-->` arrow unless truly bidirectional.
- [ ] The diagram is supported by one paragraph of prose immediately after it — diagrams summarize; they don't stand alone.
