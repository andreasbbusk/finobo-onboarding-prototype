---
name: hubspot
description: Verified facts and safety rules for the Finobo HubSpot portals. Read before writing any HubSpot API call or audit script, or debugging an `api.hubapi.com` error.
---

# HubSpot — portal facts and API constraints (Finobo)

## When to use

- Read this BEFORE writing any HubSpot API call or audit — every item here cost real time to discover and is verified against the live portals.
- TRIGGER when: writing or changing a HubSpot API call or audit script; reading anything under `docs/hubspotSync/`; adding a custom object, property, option value or association; reading property usage or fill rates; debugging a 400/403 from `api.hubapi.com`; or setting up a new sandbox or private app.
- SKIP: work with no HubSpot surface at all.

Two portals, and they are not interchangeable:

| | portal id | credential | may write? |
|---|---|---|---|
| production | `144844872` | `HUBSPOT_PROD_SERVICE_KEY` | **never** — the key carries only `.read` scopes |
| sandbox | `149544227` | `HUBSPOT_SANDBOX_SERVICE_KEY` | yes, this is the development target (eu1, `SANDBOX`, created 2026-10-14 as a copy of prod; `149352178` is superseded, `149034365` deleted). See the prod-copy notes in §6 |

What the production portal actually contains is measured in
**[`docs/hubspotSync/README.md`](../../../docs/hubspotSync/README.md)** — a summary of the
August 2026 property census, the 319-workflow audit, the flow dependency graph and the saved
lists, with the git commit that still holds the full generated documents. **Start there, not
from a fresh audit.**

The platform ↔ HubSpot sync and the custom-object restructuring were both dropped on
2026-08-12. The target object model and the scripts that produced those documents are
complete in the tag `archive/PLAT-182-hubspot-schema-project`; the facts below are portal
facts and still apply.

## 1. Safety — non-negotiable

- **Never point a write script at production.** Any write script reads
  `HUBSPOT_SANDBOX_SERVICE_KEY` only, and calls `/account-info/v3/details` first to abort
  unless `accountType === 'SANDBOX'`. Both guards, not one — a credential mix-up defeats a
  single check.
- **`--apply` is opt-in.** Default to a dry run that prints the plan.
- Prod reads are fine and encouraged. `POST /search` is a read despite being a POST.
- Never commit a key. Both are service keys, not private-app tokens, delivered via
  `.devcontainer/.env.mcp` → docker-compose `env_file`, which needs a **container restart**
  to pick up a change.

## 2. The API rejects these — all found by having them rejected

| constraint | what happens | what to do |
|---|---|---|
| A `bool` property needs **exactly two options** valued `true` and `false` | 400 "Boolean properties must have exactly two options" | the provisioner supplies them with Ja/Nej labels; don't put them in the model |
| **Max 2** `secondaryDisplayProperties` | 400 "Cannot have more than 2 secondary identifier property names" | type the field as `[] \| [string] \| [string, string]` so it can't drift |
| HubSpot **reserves the association name `{from}_to_{to}`** for the unlabelled definition it creates implicitly from `associatedObjects` | 400 "conflicts with unlabeled association name" or "already exists" | pass a different `name`; retry with a suffix on conflict |
| The v4 labels endpoint **requires a `label`** | 400 "required fields were not set: [label]" | an unlabelled custom-to-custom definition cannot be created directly — give the pair real labels, or get the pairing via `associatedObjects` |
| Creating a labelled association **also creates the unlabelled counterpart** | — | don't create both; check existing labels for idempotency |

**The one that will waste an hour:** a schema can be **created while its display config is
rejected**. A run that failed on `secondaryDisplayProperties` still created two objects with
all their properties, but left `primaryDisplayProperty: hs_object_id`. So a provisioner must
**reconcile schema display config on every run**, not only at creation, and a 400 does not
mean nothing happened — re-read the portal before retrying.

**Immutable once created:** object `name`, property `name`, option `value`, `hasUniqueValue`.
Labels, descriptions, option labels and display settings can all change later. Review names
before provisioning, never after.

## 3. Layouts and cards are not reachable from a private app

Record-page layouts, association-table cards and "object requirement" (create-form) config
have **no private-app API**. `/crm/v3/object-layouts`, `/crm/v4/object-layouts`,
`/settings/v3/record-customization` all 404; `/crm/v3/extensions/cards` needs a developer
OAuth app and 401s.

**The deadlock this causes:** a custom object cannot be deleted while it has "property
usages", and its properties cannot be deleted while a layout references them. An object whose
record page someone customised in the UI becomes undeletable via API — verified on a PoC
object where all 10 properties returned 400 "currently used in 2 places"
(`OBJECT_REQUIREMENT` + `ASSOCIATION_TABLE_CARD`), `batch/archive` failed the same way, and
clearing `requiredProperties` merely regenerated the requirement under a new id. The fix is
UI-only. Objects created purely by script delete cleanly; ones opened in the UI may not.

### Which surface has an API at all — 403 vs 404

Probed against production 2026-08-10 by `surface-probe.ts` (archived in the tag; restore and
re-run it rather than trusting this list after a scope change). **A 403 is a scope to request; a
404 means the surface cannot be scripted at any scope.**

| readable now with the prod app's CRM scopes | 403 — scope obtainable | **404 — no API, UI only** |
|---|---|---|
| properties (incl. `calculationFormula`), schemas, associations + labels, records, deal/task pipelines, owners, goals, **saved lists incl. full filter trees** | workflows (`automation`), tickets, forms, marketing emails (`content`), sequences, users, subscription types, custom events | record-page layouts, record customization / **conditional property logic**, index-page views, **playbooks**, webhook subscriptions (needs a developer app) |

Two specific traps on that table:

- **Saved lists are readable and were wrongly assumed not to be.** `POST /crm/v3/lists/search` plus
  `GET /crm/v3/lists/{id}?includeFilters=true` need no extra scope, and a list's `filterBranch` is
  the same structure as a workflow's enrolment criteria — so the same walker audits both. 207 lists
  in production, 125 distinct properties filtered on.
- **`/integrations/v1/me` looks like an installed-app list and is not.** It returns portal metadata
  (`portalId`, `timeZone`, `currency`). Installed apps and third-party integrations are **not
  enumerable from any private-app endpoint** — inventory them from Settings by hand.

### Sandbox list ids are not production list ids

The sandbox copy renumbers lists. Production list `4` is "Kundekonsulent - Dennis"; sandbox list `4`
is "Nyhedsbrev: Bankrådgivere (suppresion)". So a flow's `IN_LIST` criterion read from the sandbox
dump **cannot be joined onto production lists by id** — it produces confident nonsense, and it did
once before this was caught. Join through the list *name*, which the copy does preserve.

## 4. Reading the portal without drawing false conclusions

- **`GET /crm/v3/objects/{type}?associations=` returns one row per association *type*.** One
  associated record appears once per matching type, so a raw count of 2 is usually 1 distinct
  record. **Dedupe by id or use `POST /crm/v4/associations/{from}/{to}/batch/read`.** This
  produced a wrong "2 companies per deal" reading before it was caught.
- **`POST /search` accepts *every* property in one call** — all 488 deal properties at once.
  You do not need to chunk. 100 records per page, `sorts` + `filterGroups` work as documented.
- **`/search` silently omits `calculated: true` properties** if you build the request from a
  filtered property list. Two deal properties populated on ~71,000 records were briefly
  believed dead because of this. Calculated properties still hold values — check them with
  `HAS_PROPERTY` explicitly.
- **For real population counts use `POST /search` with `HAS_PROPERTY` and read `total`**, not
  a sample. Sampling is for shape and distribution; `total` is for "is this used".
- Property **groups** (`groupName`) are a strong hint at domain grouping — this portal's
  `bolig_1`, `familie_&_husstand`, `bankdata`, `andet_gæld` map almost exactly onto the
  custom-object boundaries.

### Reading flow definitions — three shapes that silently lose dependencies

Workflows have no declared dependencies; they reach each other only by writing a property another
one enrols on. `flow-graph.ts` (archived in the tag) reconstructs that graph, and each of these
cost a wrong graph first:

- **A re-enrolment trigger hides the property in the filter's *value*.** `reEnrollmentTriggersFilterBranches`
  reads `hs_name IS_EQUAL_TO "<property>"` plus `hs_value IS_KNOWN`. Collect `filter.property` and
  you get `hs_name`/`hs_value` and miss every re-enrolment dependency in the portal.
- **An enrolment filter can be scoped to another object.** A `filterBranch` with
  `filterBranchType: "ASSOCIATION"` carries its own `objectTypeId`, and its `filters` are
  properties of *that* object — 140 of them in this portal. Assume same-object and a deal flow
  enrolling on the associated contact's field looks like a deal-property dependency.
- **A set-property action with an `association` field writes on the associated record.** 87 of the
  548 in this portal do. Resolve `association.associationTypeId` against
  `/crm/v4/associations/{from}/{to}/labels` — ids are per direction, so the deal→contact id is not
  the contact→deal id, and `dataSources` is a second source for the ones the labels endpoint
  does not return.

Property reads also hide in Handlebars: `{{ enrolled_object.X }}` in any string, and
`{{ fetched_objects.fetched_object_N.X }}` whose object comes from the definition's `dataSources`.

### The denominator trap — the single most important reading rule

**A process property must be divided by the population of the stage that writes it, not by all
records.** `valgt_løsning` reads 2.7% filled portal-wide and looks abandoned; it is filled on
**100% of won deals**, and only 3.3% of deals ever reach won. Same for `arsag_til_afventer`
(0.9% overall, 93% of deals actually in an Afventer stage). **Fill rate alone cannot retire a
property.**

For age-based liveness, compare cohorts: this portal's Salesforce import is a single hour on
**2025-03-31 12:39–13:16**, so "high fill in the oldest records + zero in the newest" cleanly
identifies a migration leftover.

## 5. Portal-specific configuration that makes a correct-looking write wrong

- **Lifecycle stages are relabelled.** `subscriber` = "Ny", **`lead` = "Selvbook"**,
  `salesqualifiedlead` = "Lukket vundet - Kundekonsulent", `customer` = "Lukket vundet -
  Rådgiver". A new calculator lead must be written `subscriber`; writing `lead` marks the
  contact as having self-booked a meeting. **Never assume default HubSpot lifecycle semantics
  in this portal.**
- **Subscription type ids are portal-specific.** Same names, different ids: Marketing
  Information is `380001343` in production and `3306471473` in the sandbox. **Resolve
  `consent_type` → id by name, at runtime.** A hardcoded id table silently targets nothing in
  the other portal.
- **All ten consent and marketability properties are `readOnlyValue: true`** — the three
  `hs_email_optout_<id>`, `hs_email_optout`, both
  `hs_email_communication_subscriptions_*`, and the four `hs_marketable_*`. **No API caller can
  write them**, and `propertyChange` emission is not contractual for read-only properties, so do
  not subscribe to them either. Consent has to be set through the Communication Preferences API;
  native unsubscribes are only observable via a workflow with a custom webhook action.
- **A number's *unit* is carried by `numberDisplayHint`, not by its name.** Contact rates held
  percent (`4.5`) until both portals hinted them `percentage` (prod 2026-10-22, sandbox
  2026-11-02); they now take fractions (`0.045`), like deals. Never infer the
  unit — check the hint and the observed values. Never use the `percentage` hint for a value
  already in percent; it divides by 100.
- **An option's `value` can differ from its `label`, differently per property.** A "Fast"
  option had API value `Fastforrentet` on one property and `Fast forentet` — a typo baked into
  the value — on another. **Writing the label fails.** Always read `options[].value`.
- Companies (`0-2`) in production is **relabelled "Bolig / Boliger"** while still being the
  native COMPANY object. The sandbox is not relabelled. Don't be misled by either.

## 6. Sandboxes

- **The record copy is offered only at creation.** If you want data, tick it when creating the
  sandbox; it cannot be added afterwards. The cap is ~5,000 contacts, so the copy is
  **partial** and associations to non-copied records dangle.
- **HubSpot defaults every new sandbox to `US/Eastern` + `USD`.** Production is
  `Europe/Copenhagen` + `DKK`. Monetary properties with `showCurrencySymbol` then render `$`,
  and a 6-hour offset can put a synced date on the wrong day. Fix in Settings → Account
  Defaults; **no public API**. This has now happened on two consecutive sandboxes — check it
  on every rebuild.
- **The current sandbox (`149544227`) is a prod copy without records.** Contact properties came
  across (158 of the 178 the v4 upload writes); the 20 loan slot 4 and 5 properties are missing
  (unknown whether prod has them); `hs_marketable_status` is read-only. 0 contacts, 0 deals.
  Workflows, meeting links and custom-event definitions were not checkable (403, missing scopes).
- **Custom behavioural event names are portal-specific.** v4's `pe310519663_calculator_form_submit`
  carries the prod portal id, so the sandbox needs its own event name.
- **Account defaults are not copied from prod** (timezone US/Eastern, currency USD); set them by hand.
- **Subscription types do not carry over** with the same ids (see §5).
- **The workflow copy arrives with every flow `isEnabled: false`.** The old sandbox (149034365,
  since deleted) held all 319 production flows with full definitions, but the enabled flag is not preserved — so the
  sandbox can tell you what a flow *does* and never whether it is *live*. Production reports 247
  active. Reading definitions from the sandbox is fine and is what the archived workflow audit
  ([summary](../../../docs/hubspotSync/README.md#what-the-removed-documents-found)) did;
  deleting anything on that basis is not.
- objectTypeIds are per portal. **Resolve custom objects by `name`, never by a hardcoded
  `2-…` id** — a hardcoded id is why the loan PoC card broke when its object was deleted.
- The **echo `sourceId`** is per portal **and** per app, and cannot be derived from the app id.
  It must be observed from a webhook log. A sandbox value is useless in production.
- Webhook subscriptions need a **developer app**, not a private app or a service key: service keys are
  account-level and cannot own subscriptions.

## 7. Scopes that gate common work

Read-only, and worth requesting up front rather than discovering one 403 at a time.
**The production private app `38847168` has 39 CRM read scopes and no `automation`**, so
`GET /automation/v4/flows` returns 403 `MISSING_SCOPES` there; the sandbox key needs it only to read workflows (optional).
Sandbox key, for agent testing: `crm.objects.contacts.read/write`, `crm.schemas.contacts.read`,
`scheduler.meetings.meeting-link.read`, `analytics.behavioral_events.send`, and optionally
`automation` to read workflows.
`automation` (workflows — required before any property can be safely retired),
`communication_preferences.read` (subscription definitions), `forms`, `crm.lists.read`,
`business-intelligence`.

**No property should be deleted without an `automation` check.** A 0%-fill property can still
be read by an active workflow branch, a list, a live form field, or a saved report. Any
retirement list produced without those scopes is a *candidate* list — say so.

## Pre-finalize checklist

- [ ] Any write script reads the sandbox credential only **and** asserts `accountType === 'SANDBOX'`.
- [ ] Nothing was written without an explicit `--apply`.
- [ ] Association counts came from v4 batch read, or were deduped by id.
- [ ] Any "this property is unused" claim used `HAS_PROPERTY` totals, was divided by the right
      denominator, and accounts for `calculated` properties.
- [ ] New option values were read from `options[].value`, never assumed from the label.
- [ ] Numeric units were checked against `numberDisplayHint` and observed values.
- [ ] Subscription types and objectTypeIds are resolved by name at runtime, not hardcoded.
- [ ] Any retirement claim is labelled a candidate unless an `automation` check has run.
- [ ] Any new measurement of the portal was written back into `docs/hubspotSync/README.md`, so the next
      reader starts from it rather than re-deriving it.
