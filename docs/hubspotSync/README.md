# HubSpot — production portal audit

What the production HubSpot portal (`144844872`) actually contains, measured read-only in
August 2026, plus the design that was drawn for syncing it. The platform ↔ HubSpot sync and
the custom-object restructuring were both dropped on **2026-08-12**. The six generated audit
documents (about 5,600 lines) were taken out of the tree in PLAT-1151; their key findings are
summarised below, and the full files are [recoverable from git](#what-was-archived-and-how-to-get-it-back).
The numbers are an August 2026 snapshot, not today's portal: re-measure before acting on one.

Read this before answering "is this property used", "what breaks if I delete this
workflow", or "how much would restructuring the portal cost".

## The short version

**1,664 property definitions** across contacts, companies and deals. 819 are HubSpot's own,
leaving **845 authorable business properties**, of which 219 were judged to survive, 305 to
retire and 321 to belong on some other object.

**319 workflows**, of which production reports 247 active. **223 are started by another
flow** rather than by a person or a form, 14 write-loops exist, and **29 properties have
every one of their writer flows on the delete list while a surviving flow still reads
them** — those 29 are what turn a planned deletion into an outage.

Three findings worth keeping in mind whenever this portal comes up:

- **Today's "Bolig" is a label hack.** The native Companies object (`0-2`) was renamed in the
  UI; structurally it is still `COMPANY`, which is why banks and boliger sit on one object.
  Four of its 42 business properties carry data, and `name` and `fuld_adresse_unik` hold the
  same Danish address string.
- **The slot problem is in the associations too**, not just in property names —
  `Primær`/`Sekundær` for the co-applicant, `Bank 1..5`/`Vinder bank` for the tender.
- **Fill rate alone cannot retire a process property.** `valgt_løsning` reads as 2.7% filled
  and is in fact on 100% of won deals; only 3.3% of deals ever reach won. Always divide by
  the population of the stage that writes the property.

## What the removed documents found

Portal-configuration facts that came out of these audits (relabelled lifecycle stages,
read-only consent properties, per-portal subscription type ids) now live in the
[`hubspot` skill](../../.agents/skills/hubspot/SKILL.md).

**`usage-audit.md` — the property census** (prod, 2026-08-04). 70,022 contacts, 73,328
companies, 70,895 deals. A portal-wide `HAS_PROPERTY` count of the 845 authorable properties
put each in one bucket: keep 219 (contacts 125, companies 5, deals 89); retire 305 (75 DEAD
with 0 records, 115 TRACE with 1–25, 61 LEGACY-ONLY with nothing since 2025-10-01, 54
duplicate lanes); move to a custom object 321. It listed 16 data-quality defects, among them
`gclid__c` holding the literal string `undefined` on 30,409 of 34,136 records, strict E.164
`mobilephone` conformance falling from 92.6% to 19.8% on the newest contacts, and the loan
`rente` unit differing between deals (fractions) and contacts (mostly percent, 254 ambiguous).
Pipelines: Kundecentret holds 90% of deals and 48% of the portal never leaves "Ny"; 2,329
deals (3.3%) were ever won.

**`retirement-candidates.md` — 626 rows**: every property in the retire (305) and move (321)
buckets above, by reason, object and group, with portal-wide and since-2025-10-01 record
counts. A **candidate** list only; see the verification gap below.

**`workflow-audit.md` — all 319 flows**, read from the 2026-08-04 sandbox copy, with a
hand-assigned verdict per flow: delete 126 (39%), modify 22, keep 171 (of which 6 are
HubSpot's own). 60 of the deletes need nothing built first: 16 dead, 17 finished one-off
backfills, 10 duplicates, 17 replaceable by a calculated property. 8 flows POST to an external
endpoint (7 to Make, 1 to the Finobo SMS app), 6 run custom code, 4 use CloudFiles.

**`workflow-dependencies.md` — the flow → flow graph**, rebuilt by joining every property
write against every property read: 2,446 edges (1,693 TRIGGER, 317 BRANCH, 436 READ), 223
flows started by another flow, 103 that re-trigger themselves, 14 write-loops (the largest a
43-flow knot) and a deepest chain of 192 flows. The shared buses are `dealstage` (21 writer
flows, triggers 90) and `konverteringspunkt__c` on contact (11 writers, triggers 22).
**29 properties have no surviving writer**: every flow that writes them was on the delete
list while a kept flow still reads them, so deleting as planned silently breaks the reader.
Deal unless noted: `customer_name__c`, `forste_mode__c`, `mode_to__c`, `fuld_adresse__c`
(deal and contact), `radgiver` (contact), `dato_fm__c`, `seneste_opkald`,
`bankr_dgiver_e_mail__c`, `n2__mode_tidspunkt` (contact), `addresse`, `aflysningsarsag`,
`bank_1`–`bank_5`, `bank_1_navn`, `bank_2_navn`, `bank_3_navn`, `bank_5_navn`,
`endelig_bank_valgt`, `by`, `postnummer`, `n_ste_opkaldstidspunkt`,
`primary_contact_full_name`, `salgs_note`, `tilbud_modtaget__c`, `what_form_of_meeting__c`.
Clear a row by keeping one writer, moving the write elsewhere, or deleting the reader too.

**`lists-audit.md` — all 207 saved lists** (prod; 94 dynamic, 113 static; 146 contact, 61
deal), filtering on 125 distinct properties. **94 lists filter on a property the restructuring
would move or retire**, so they would silently change meaning or empty. Lists turned out to be
readable with the CRM read scopes prod already has (`POST /crm/v3/lists/search`).

**`migration-scope.md` — what a restructuring would cost** (prod, 2026-08-10). **Four surfaces
have no private-app API at all** (record layouts, conditional property logic, index views,
playbooks): UI work only. Workflows, tickets, forms, marketing emails, sequences, subscription
types and users returned 403, each one scope away. Measured estimate: 35–66 engineer-days
(about 7–13 weeks for two engineers), with playbooks, tickets and Make scenarios not yet
countable.

## The sync design, in two pictures

The sync itself was never built, but the shape it would have taken is worth keeping: it is
the same shape any future outbound integration needs, and both directions were worked out in
detail before the project stopped.

**Platform → HubSpot.** A user update patches the table and inserts an outbox row **in one
transaction**, so nothing is queued for a change that rolled back. A scheduled job claims a
batch, upserts to HubSpot, and deletes each row that succeeded. A failure increments the
attempt counter and goes back on the queue; past three attempts it lands in a dead-letter
table and notifies.

![Platform to HubSpot data sync](./PlatformToHubSpot.png)

**HubSpot → Platform.** A webhook arrives, its signature is verified and the event deduped on
`eventId`. **Events our own writes caused are dropped here** (`changeSource == platform`) —
without that, every outbound write bounces straight back as an inbound one. What survives is
queued raw, then mapped, verified and upserted **only if `occurredAt >= updated_at`**, so a
delayed webhook cannot overwrite a newer local value. Same retry and dead-letter path.

![HubSpot to Platform data sync](./HubSpotToPlatform.png)

Two caveats before anyone builds from these:

- The Platform → HubSpot diagram shows a **Supabase Edge Function**. That was reversed later:
  the drains were to be service-token-guarded endpoints in `apps/api`, scheduled by
  `pg_cron` + `pg_net`, keeping all external integration behind the API boundary as the root
  `AGENTS.md` requires.
- The retry arrow is drawn as a plain attempt counter. The final design split failures in
  two — transient (network, 429, HubSpot 5xx) breaks the circuit and does **not** count
  toward dead-lettering, so a 15-minute outage cannot dead-letter the whole queue; only
  permanent per-record failures (400, validation, conflict) count.
- Whatever schedules the drains must allow only one at a time, and must do that with a
  **lease row**, not a session advisory lock: our jobs reach Postgres through a connection
  pool, where `pg_try_advisory_lock` is taken on one pooled backend and unlocked against
  another. The lock leaks, every later run fails to acquire it, and the queue quietly stops
  draining with no error.

## The verification gap — read this before deleting anything

The retirement list is a **candidate** list, and stays one until each of these is closed:

- The production private app (`38847168`) has 39 CRM read scopes and **no `automation`**, so
  the workflow documents were built from HubSpot's **2026-08-04 sandbox copy** of the
  production estate. That copy arrives with every flow `isEnabled: false`, so it can say what
  a flow *does* and never whether it is *live*.
- **Forms and reports are still unchecked** (both need scopes the prod app lacks). Saved
  lists *are* checked — they turned out to be readable with the scopes already granted.
- A 0%-fill property can still be read by an active workflow branch, a list, a live form
  field or a saved report.

A one-deal trace (removed in PLAT-1151 because it held customer data) narrowed the gap from the other end: it read **production
property history**, so every workflow named there provably ran on live data. It
contradicted one verdict — `Mads digital test for 2. mødetidspunkt`, marked DEAD, is the only
flow in the estate that writes `mode_to__c`, and seven flows read it.

## What was archived, and how to get it back

The six audit documents summarised above (`usage-audit.md`, `retirement-candidates.md`,
`workflow-audit.md`, `workflow-dependencies.md`, `lists-audit.md`, `migration-scope.md`) are
complete at staging commit **`e66f00f55`**, the last commit that has them:

```bash
git show e66f00f55:docs/hubspotSync/workflow-dependencies.md
```

The **target** model and the tooling that produced these documents were not carried forward.
They are complete in the annotated tag **`archive/PLAT-182-hubspot-schema-project`**:

- `hubspot/src/object-model.ts` — the five-object target schema (the declarative source of truth)
- `hubspot/docs/data-model.md` — its prose companion, referenced throughout these documents
- `hubspot/docs/rollout-plan.md` — the phased rollout plan (in Danish)
- `hubspot/scripts/` — `provision.ts` plus the five read-only audit scripts
  (`workflows`, `audit-workflows`, `flow-graph`, `lists-audit`, `surface-probe`) that
  generated the six audit documents

```bash
# the tag lives on origin; fetch it if `git tag -l 'archive/*'` shows nothing
git fetch origin tag archive/PLAT-182-hubspot-schema-project

# read one file without checking anything out
git show archive/PLAT-182-hubspot-schema-project:hubspot/docs/data-model.md

# restore the whole workspace to inspect or re-run it
git checkout archive/PLAT-182-hubspot-schema-project -- hubspot/
```

Restoring `hubspot/` also restores its `package.json`; it needs re-adding to
`pnpm-workspace.yaml` before `pnpm --filter @finobo/hubspot …` resolves.

Portal facts, API constraints and the traps that produced wrong readings live in the
[`hubspot` skill](../../.agents/skills/hubspot/SKILL.md) — read that before writing any
HubSpot API call.
