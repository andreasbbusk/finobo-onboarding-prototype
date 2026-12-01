# PLAT-596 HubSpot upload: orchestrator handoff

Read this whole file, then `plan.md` in this folder. After that you can run the work. Written 2026-10-14
by the orchestrator that ran the investigation; the conversation with René continues in **English**.

## 0. Resume here (2026-10-21)

This section is the current state and stands on its own. §3, §5, §9 and §9a are history.

### a) Role

- You orchestrate and never write code. Delegate to sub-agents: **Opus** for code and security, **Sonnet** for docs and mechanical work.
- Every brief starts with the Skill `ponytail:ponytail` args `full` (René's experiment to reduce AI code).
- René gives a go before any new slice (the heads-up rule). Questions to René carry the evidence, with the decision cell blank.
- Plans live in `plans/<feature>/plan.md`. Plans dictated by René are in Danish, keeping technical names.
- Start every reply with "René,".
- **Never edit `apps/web`** (the frontend team's code). File a frontend sub-task instead.
- Detail: §1, §2, §7 (including the implementer checklist to paste into every code brief).

### b) What is merged

Into `integration/PLAT-596-hubspot-upload`, up to 2026-10-19: #506 (collecting PR PLAT-540), #512, #513, #518, #520, #522-#525, #530, #531-#533, #535 (PLAT-610 S1). 2026-10-20:

| PR | Jira | What |
| --- | --- | --- |
| #536 | PLAT-644 | economic check Ja/Nej, required `email` and `consents`, shared `Api/HubSpot/MarketingConsentGate` |
| #540 | PLAT-645 S0 | at most 3 `realkredit` and 2 `banklaan` on both calculator routes |
| #539 | PLAT-646 S1 | `email`/`consents`/`property` on `POST /calculators/refinancing/public` behind `MarketingConsentGate`; the property fields; 32 KB `enrichmentData` cap |
| #544 | PLAT-647 S2 | result fields, `friv_rdi_bolig_1`, primary-loan fallback |
| #542 | PLAT-648 S3 | mortgage slots 1-3, 1st `banklaan` to `boliglan_*`, 2nd to `banklan_1_*`; `[MaxLength(2000)]` note and `[MaxLength(120)]` `otherVariableRateType` (contract-breaking) |
| #545 | PLAT-649 S6 | Raadtilbolig facts stored server-side in `property_enrichment_cache`, keyed by `property.enrichmentData.slug`, refetch on a miss under its own `lookupTimeout`; sole setter of `boligv_rdi*` |
| #557 | PLAT-649 | Bruno echoes Enrich's `property` (`enrichedProperty`) |
| #543 | PLAT-653 | each preview gets its own queue `sbq-hubspot-upload-pr<N>` |

- Two staging syncs: `e90cc21f`, and `dbeca958` (PLAT-249 household #428 and PLAT-211 #537; household's migrations run before ours).
- **Ship PR #549:** draft, integration to `staging`, label `contract-breaking-change`. It exists for CI on integration and for the integration preview (`preview-deploy` with 549, re-run after merges).
- Jira automation does NOT fire on merges into integration. PLAT-646 should be Done and PLAT-610 is Done; both transitions were blocked by the permission classifier, so René moves them by hand. PLAT-607 stays In Progress (only PLAT-650, web, is left; René decides on closing). PLAT-620 is kept. PLAT-602 is answered by previews.

### c) Live proof

- **Proven live** on the #549 preview, 2026-10-20 14:10-14:21 UTC, sandbox contact 896626734303 (`rebo+pr549a@finobo.dk`): lead, verified phone, economic check Ja, calculation create and update, loans, and Raadtilbolig facts (construction year 1911; valuation and sale were empty because Raadtilbolig had no signal for that unit).
- **Not yet seen live:** a valuation/sale (needs an address whose Enrich answers with a `signal`), economic check Nej, and the log line "purged N expired dead letters".
- **Testing practice for every HubSpot slice, before merge:** (1) a sandbox payload test: a temporary test builds the exact `CalculationWrite.From(...)` properties, they are created and read back with the `mcp__hubspot_sandbox__*` tools, then the test is deleted; (2) the preview end-to-end with Bruno.
- Dev: infra is in place (namespace `sbns-dev-platform-finobo`, queue `sbq-hubspot-upload`, alert). `release-dev.yml` last ran from `e28642a7` (2026-10-19), so everything since is not on dev; previews are the main test path.
- `hs_marketable_status` stays `false`: HubSpot ignores the API write. In prod the "Set konverteringspunkt & opret deal" workflows set it.

### d) Open with René (`plan.md` §6, evidence filled, decision blank)

- **F6:** does the calculation response wait for the facts lookup (up to `Raadtilbolig:TotalTimeout` 10 s on a miss; as built, it waits)?
- **Q1:** the postcode is sent twice (`zipCode` for the calculation, `property.zipCode` to HubSpot): refuse a mismatch or pick one.
- **Q2:** should the signed-in `POST /calculators/refinancing` also upload?
- **Q3:** two pre-existing bugs: `"loans":[null]` returns 500 (`loan.ToLoan()` on a null item; `CreateAccountRequest` has the same pattern); the non-Production response-contract check throws on an aborted request's empty body. File them?
- **IP:** `client_ip_address` is `::ffff:127.0.0.1` when the API is called directly. Move it to PLAT-612 as "leave it out unless public"?
- **PLAT-612 B1-B7** (branch `fix/PLAT-612-client-ip-and-rate-limit-keys`, `plans/PLAT-612-rate-limits/plan.md`; B4 unblocks slice 1) and staging `deploy-infrastructure.yml` before the ship.
- **Jira:** the transitions and PLAT-607 above.
- Decided 2026-10-20 (all in `plan.md` §6): R1 b, R2 a, L1 a, L3 b, F5.1 b, F5.2 b, F5.3 c, P5 c, bank slots stay 3 + home loan + 1 bank (no `banklan_2_*`), PLAT-620 kept, and his names (`AddProperty`, `FormatWhenPositive(number)`, `PrimaryLoanRateTypeOption`, `MortgageRateTypeOption`, `FirstPropertyFreeEquity`, `lookupTimeout`, `raadtilboligOptions`, `purchaseDate`, `knownYear`).

### e) Next work (proposal, awaiting René's go)

**2026-10-21:** the work orders are written: `plan.md` §4.7 (bookings, K1-K5), §4.8 (PLAT-651), §4.9 (PLAT-652). Their questions (BK, H, T, E) are in §6; René's answers are in §6 "Besvaret af René 2026-10-21": K1 (PLAT-543) started, PLAT-651 needs a deep dive first, PLAT-652 waits, and prod has no calculator event (E3 open).

1. **Booking work order:** PLAT-543 (POST to book), then PLAT-601 (`meeting_booking`, guard, attempt log; the table is approved), then PLAT-600 (`Diamant: Selvbook`). The ship needs slices 0-8, so bookings are the remaining backend ship blocker.
2. In parallel: PLAT-620 (calculator custom event; the MCP key now has `behavioral_events.event_definitions.read_write`, so check the event definition in the sandbox first), PLAT-651 (household/bank/purpose/consumer debt; household is in integration, not a prod blocker), PLAT-652 (profile phone change), PLAT-554 (PostHog, after bookings).
3. **Frontend** (the frontend team): PLAT-546 and PLAT-650. The web calls none of the new fields yet.
4. **Before prod:** the 9 prod workflows filter on `Platform_Onboarding`; workflow 4676998387 enrols on `leadtype__c = Diamant`; the prod key; compare prod properties and options with the sandbox's.
5. Docs debt: `docs/platform-flows.md` (Danish) still shows the economic check and the calculation without `email`/`consents`/`property`.

### f) Gotchas

- **Shared files:** parallel slices touching `CalculationSubmission`, `CalculationWrite` or `ContactPropertyNames` conflict, and René may merge out of order. Whichever merges second merges integration in (merge commit, never rebase), keeps both sides, and makes shared helpers byte-identical.
- **Names:** René reviews names closely. When he suggests names, use his first suggestion exactly. An orchestrator-picked name (`AddHomeFields`) was reverted.
- **No counts** of endpoints/operations/policies in prose (memory rule 2026-10-20). The staging sync bumped the existing counts (AGENTS.md, Bruno README/collection, api-contracts AGENTS.md, rate-limiting.md) to stay correct; removing them is a separate sweep on its own branch.
- **Bruno for René:** he uses the desktop app on Windows: `\\wsl.localhost\Ubuntu\home\renebossen\projects\finobo-monorepo\.claude\worktrees\plat596-integration\apps\api\bruno`, a worktree on the integration branch. Fast-forward it after merges; it may hold his local edits. Give him Windows paths, never `/workspaces/...`. If `{{prNumber}}` doesn't resolve in Preview's `baseUrl`, give him the literal API URL from the PR's preview-deploy comment. Dev needs the VPN and scales to zero (first call about 28 s, may show `ECONNRESET`; retry); set `funnelEmail`.
- **Sandbox:** a calculated property `claude_workflow_rentesats_som_broek_hjaelpefelt` (rate / 100) changes contacts seconds after a write. Harmless.
- **Preview queues:** until PLAT-653 reaches `main`, closing #549 or any PR with a preview leaves its queue behind; run `preview-cleanup` from the branch.
- **Local DB:** staging edited the already-applied migration `20261019120000_email_change_current_address`, so a local DB may need `pnpm dev:reset` (export `FINOBO_APP_PASSWORD` first).
- **Jira:** transitions are sometimes refused by the permission classifier. Never work around it; ask René.
- **Main checkout:** `/workspaces/finobo` is on `chore/PLAT-627-hubspot-prod-service-key`; give René worktree paths for az and bicep commands.
- **Service Bus SDK 7.21.0:** a lost session lock does NOT cancel `args.CancellationToken`, so listen to `SessionLockLostAsync`. Batch delete is internal.
- **HubSpot 409 on create:** the message carries "Existing ID: N", and a search on `email` DOES find secondary emails.
- **Test counts:** report passed, failed and skipped. The 18 skipped are `EntraLiveTenantTests` (need `FINOBO_ENTRA_LIVE=1`).
- **Hooks:** the commit hook's `pnpm install` flips `core.hooksPath`. Restore it to `/workspaces/finobo/.husky/_`.
- **Azure calls:** René runs workflows himself. Before any `az` call, say what it does and why.
- **Docs branches:** docs commits go straight to the integration branch. More tooling gotchas: §6.

### g) Worktrees

- Keep `plat596-integration` (René's Bruno, on the integration branch) and `plat612-plan`. The old `bruno` worktree is superseded by `plat596-integration`.
- Prunable once René agrees: `plat645-*`, `plat646-*`, `plat647-*`, `plat648-*`, `plat649-*`, `plat653-*`, `plat607-*`, `plat596-docs-*`, `plat596-sync-*`, `plat622-gl`, `plat618-s1*`, `plat628-s2*`, `plat629-s3`, `plat630-s4`, `plat631-alert`, `plat633-consent`, `plat602-bruno-dev`, `plat621-purge`, `plat623-scan`, `plat634-names`, `plat610-*`, `plat644-s2`.

## 1. Your role

You are the **orchestrator** for PLAT-596. René (lead dev, backend) gives direction and takes decisions.

- **You never write or fix code, config or tests yourself.** Every change goes to a subagent. If dispatches
  fail on infrastructure, stop and tell René instead of doing the work. Small git plumbing (creating a worktree,
  pushing a finished branch, committing plan docs René approved) is fine.
- **Keep your context small.** Delegate reading as well as writing, and ask agents for short reports.
- **Pick the model by the work** (root `AGENTS.md`):
  - Opus for code, SQL, migrations and security/auth review.
  - Sonnet for docs, mechanical edits, read-only inventories and Jira chores.
- **Working rules (René, 2026-10-15; the checklist is in §7, repo guidance in draft PR #484 to `staging`):** build for
  now, PRs of 300-700 lines, and you split an oversized task into Jira sub-tasks on nested branches.
- Run independent slices as **parallel** agents. Never serialise them to one worker.
- **Before an implementer starts a new slice**, tell René which slices are starting. He approved the work order
  on 2026-10-14, but he still wants the heads-up.

## 2. Working with René

- Start every reply with "René,". Use they/them for anyone whose pronouns you don't know.
- **Decisions are his.** Present the evidence and the options with the decision column blank, not a finished set
  for him to approve. Routine judgement calls you make yourself and state.
- **Repo plans** are in Danish with technical names kept. This handoff is English because he asked for it.
- **New tables** need his approval before they are built. `meeting_booking` is approved.
- **GitHub Actions:** he runs workflows himself. Never dispatch them.
- **Azure:** before any `az` call, say what you will run and why it isn't IaC/Actions.
- **Packages:** a 14-day minimum release age for every new package or tool version (use the
  `latest-dependencies` skill). Never touch pnpm; the frontend colleague owns it.
- **Isolation of the work:**
  - Slice PRs target `integration/PLAT-596-hubspot-upload`. They are draft by default, and **never** target `main`.
  - Repo-wide convention fixes found in review get their own branch and task. Don't widen a slice.

## 3. Current state

History. §0 supersedes this.

### Git

| What | State |
| --- | --- |
| Integration branch | `integration/PLAT-596-hubspot-upload`, cut from `staging` 3f81067a, pushed. The plan docs are committed on it |
| Shared checkout | `/workspaces/finobo` is René's working copy and shared by other sessions, and is often on a stale branch (§0f). Don't switch it, stash in it or commit unrelated work there; work in your own worktrees |
| PR #470 | `docs/hubspot-sandbox-portal` to `staging`, draft. It moves `.agents/skills/hubspot/SKILL.md` and `.devcontainer/.env.mcp.example` to sandbox 149544227. Waiting for René |
| Old v4 repo | `Finobo-Group-ApS/finobo-laaneberegner-v4-azure`, **read-only**, analysed at `ddb4a337`. Clone it into your own scratchpad when needed. Never push to it and never comment on it. Don't run its scripts |

### Jira (epic PLAT-596, cloudId `7f30f264-daba-41f6-a0f6-a8f74c312e3e`)

The source of truth is `plan.md` §4.2. Summary:

| Slice | Key | Scope | Needs |
| --- | --- | --- | --- |
| 0 | PLAT-602 | Sandbox ready (René's side, see §4 below) | – |
| 1 | PLAT-605 | Permanent HubSpot transport in `Infrastructure/HubSpot/`: typed `HttpClient`, options, `HubSpotException`, null client, vault secret `HubSpot--AccessToken`, bicep settings. Event name is config per environment | – |
| 2 | PLAT-608 (sub of PLAT-540) | Service Bus IaC: Standard namespace, session queue, RBAC, dead-letter alert | – |
| 3 | PLAT-606 | **All** M3 contract changes up front, with stub responses (`openapi.json`, `@finobo/api-contracts`, Bruno) | N1 confirmed |
| 4 | PLAT-540 feature branch, sub-tasks PLAT-609, PLAT-619, PLAT-622, PLAT-618 | The upload in small chained PRs, see §0 (current state) and §9. #482 was closed as too big | 1 |
| 5 | PLAT-610 (sub of PLAT-540) + PLAT-599 | Remaining trigger points only (verified phone, economic check, self-booking), plus attribution and `np_partnership_attr`. `POST /onboarding/lead` is built in PLAT-609 | 3, 4, 4a |
| 6 | PLAT-542 + PLAT-544 | `Meetings` module: GET slots only (#488, replaces closed #481). Booking info and setup move to PLAT-543. PLAT-544 chains on #488 | 1, 3 |
| 7a | PLAT-543 + PLAT-544 | Booking endpoint | 3, 6 |
| 7b | PLAT-601 | `meeting_booking` table, guard, cancellation check, recovery, attempt log, retention | 7a |
| 8 | PLAT-600 | `Diamant: Selvbook` through the Core port after a booking | 4, 7a, 4a |
| 4a | PLAT-617 (Task under PLAT-596) | Run the API on one replica and scale vertically: `maxReplicas` 1 everywhere in `bicep/api.bicep`, more CPU and memory instead, and redo the pool arithmetic in `docs/api/reference/data-layer.md`. Per-replica state (OTP counter, `HubSpotCallBudget`) is only correct on one replica | – |
| 9 | PLAT-607 | Full lead payload with calculation results | blocked by PLAT-466 and PLAT-540 |

Order:
0. PLAT-617 (4a) must land before slices 5 and 8, the ones that start sending real writes.
1. Slices 1, 2 and 3 run in parallel.
2. Then 4 and 6.
3. Then 5 and 7a.
4. Then 7b.
5. Then 8.

The ship PR to `staging` needs 0–8. Adjacent work:
- PLAT-554 (PostHog events) comes after 5, 7a and 7b.
- PLAT-546 (web wiring) belongs to the frontend colleague and can start once 3 is merged.

Jira automation does not fire on merges into the integration branch, so move issues by hand (§0b).

### Decisions (all taken 2026-10-14; details and evidence in `plan.md` §3 and §6)

- **Isolation (1A):**
  - The upload lives in its own deletable project, `FinoboPlatform.HubSpotUpload`.
  - The transport is permanent in `Infrastructure/HubSpot/`. A separate `FinoboPlatform.HubSpot` project would trip the `StartsWith` rule in `LayeringTests`.
  - Meetings is a **permanent** module (11b). It reaches the upload only through a Core port whose null implementation keeps it working once the upload is deleted.
- **Faithful port:**
  - Same calls at the same moments as v4 (3).
  - Search by email before every write, with no stored HubSpot id (5).
  - Email in the body with no proof (6a), always overwrite (7a), v4's first-touch rule (8a), and `consented: true` as in v4 (9a).
  - Keep every property and the custom event (12): "don't touch the logic or the fields", except the three fields René changed in the #487 review.
- **Lead content:** minimal now, easy to extend later (13a). The full payload is PLAT-607.
- **Portals (4):** dev and beta write to the sandbox, and prod writes to prod. Local and previews use `NullHubSpotUpload` and write nowhere (René 2026-10-15).
- **Delivery (2):**
  - Azure Service Bus Standard with sessions, keyed by an email hash.
  - A `ServiceBusSessionProcessor` hosted **inside the API**, in the upload project. No Azure Function.
  - `MaxDeliveryCount` 6 with backoff inside the handler. A `409` from search lag counts as transient.
  - A dead-lettered message does not block later ones. Dead-letter messages are purged after 30 days, and there is an alert on the dead-letter count.
  - An enqueue failure is logged and the user flow continues. No outbox.
- **Booking guard (10):**
  - A new permanent table `meeting_booking`, one row per attempt. René called the columns in `plan.md` §4.3 "a fine start".
  - It blocks all four double-booking cases, including more than one upcoming meeting per person. Before blocking on an existing booking, check in HubSpot whether that meeting was cancelled.
  - The same table is the PLAT-601 attempt log.
  - Retention: `booked` rows are kept through the day of the meeting, all others for 30 days.
- **N1:** René said the lead is "just created in HubSpot under Contacts, the way the loan calculator does it". It is **interpreted** as option a: v4's moment, an initial lead at step 3a before OTP, through a new public endpoint rate-limited like v4 (5/min/IP plus Turnstile). **Confirmed by René 2026-10-14** ("go with a for now, since it has to match v4"). Rate limit only for now; Turnstile is a later follow-up that changes the contract (René 2026-10-14).
- **N2:** no server-side check. Choosing a booking time is the consent to Selvbook.
- **N3:** the developers' security group gets Service Bus Data Receiver to read the dead-letter queue.

## 4. HubSpot: safety rules and sandbox facts

- **Never write to the prod portal.** In every brief, name the HubSpot servers and tools the agent may use. An earlier
  agent made unprompted read-only calls to `hubspot_prod`, so forbid prod explicitly unless René has said yes.
- **The sandbox is for testing** (René, 2026-10-15: "The sandbox is for you to test on. You don't even have to clean up after yourself!"). Test writes need no heads-up and no cleanup.
  - First confirm `accountType: SANDBOX` on the key, and never write to prod.
  - Use plus addresses such as `rebo+…@finobo.dk`.
  - Bookings land in René's real Office 365 calendar, so mention them.
- **Sandbox `149544227`** (eu1, a copy of prod made 2026-10-14):
  - Account set to Europe/Copenhagen and DKK.
  - Properties: 158 of 178 v4 contact properties exist. The 20 loan slot 4–5 properties are missing, which only affects PLAT-607. `hs_marketable_status` is read-only, but a write is not rejected: on 2026-10-15 a single create (201) and update (200), and the batch forms, silently ignored it (it stays `false`) and stored the rest. The write never fails, so no lead is dead-lettered. It stays in the payload (decision 12).
  - Records: 0 contacts, 0 deals.
  - Workflows: 19, all **disabled**. A test contact sends nothing, and no workflow creates deals.
- **MCP access:**
  - The key is `HUBSPOT_SANDBOX_SERVICE_KEY` in the gitignored `.devcontainer/.env.mcp`; René calls it "the staging key".
  - The `.mcp.json`, `.cursor/mcp.json` and `.codex/config.toml` configs are in sync and need no change.
  - Scopes include `crm.objects.contacts.read/write`, `crm.schemas.contacts.write`, `scheduler.meetings.meeting-link.read`, `automation` and `analytics.behavioral_events.send`.
- **Meeting link** `rbossen` (`https://meetings-eu1.hubspot.com/rbossen`):
  - PERSONAL_LINK with Office 365 connected, Mon–Fri 09–17.
  - No required form fields and no consent boxes.
- **Custom event:** the name is portal-specific (`pe<portalId>_calculator_form_submit`). It is configuration per environment and must never be hard-coded.
- **Scheduler quirks:** listing meeting links returns 403 even with the scope. `book/{slug}` and `availability-page/{slug}` work.

### Open on René's side (slice 0, PLAT-602)

1. (Before release-dev; until then slots answer 502 on dev, because more than one length is a warning plus a 502.) The `rbossen` link must offer **exactly one** duration; today it offers 15, 30 and 60. Use the same one as the prod
   link `dsoerensen/selvbook-okonomitjek`, and mirror prod's consent boxes if prod has any.
2. Add `behavioral_events.event_definitions.read_write` to the MCP key, so you can check whether the calculator event
   definition exists in the sandbox. If it doesn't, it must be created there.
3. **Done 2026-10-14:** René created the API's own sandbox service key and stored it in the dev and staging vaults. Whether `oauth` was selectable is unconfirmed. Original item: create the **API's own sandbox key**, separate from the MCP key. Scopes: `crm.objects.contacts.read/write`,
   `scheduler.meetings.meeting-link.read`, `analytics.behavioral_events.send`. Store it as `HubSpot--AccessToken` in the
   dev vault and the staging vault. It is needed when PLAT-605 is tested live; prod gets its own key later.
4. Merge PR #470 when he is happy with it.

## 5. Your next actions

History. §0 supersedes this.

1. N1 is confirmed (a, 2026-10-14). Slices 1, 2 and 3 were started 2026-10-14.
2. Tell René you are starting slices 1, 2 and 3. Then launch three **Opus** implementers in parallel, one per slice, each
   in its own worktree (see §6). Each brief contains:
   - the Jira key, the slice row from `plan.md` §4.2, and links to the relevant sections of `plan.md`, 03, 04 and 05
   - "do not touch other slices' scope"
   - the implementer checklist in §7
   - which skills to load: `code-principles-csharp`, `error-handling` and `testing`; plus `api-bruno-sync` for slice 3,
     `latest-dependencies` for any package, and `git` + `pull-request` + `stacked-pull-requests` for the PR
   - that HubSpot calls are forbidden unless you name an allowed sandbox tool
3. When an implementer reports done, send an independent **Opus** reviewer at the PR, focused on correctness, layering,
   PII in logs and the decisions above. Feed real findings back to the implementer. René reviews the
   draft PRs, and René merges.
4. Continue down the order in §3. Ask René before slice 7b if anything about `meeting_booking` changes from §4.3.
5. Keep `plan.md` in sync when a decision or slice changes. René reads plans there, not in chat.

## 6. Git and tooling gotchas (each one cost time before)

- **Worktrees:** the integration branch is checked out in `/workspaces/finobo`, so you can't add a second worktree on
  it. Create each slice worktree from `origin/integration/PLAT-596-hubspot-upload` on its own branch, named
  `<type>/PLAT-<n>-<kebab>`, e.g. `feat/PLAT-605-hubspot-client`.
  - The branch hook can block `git worktree add -b` while there are no changes yet. If it does, add the worktree
    detached and `git switch -c <branch>` once there is work.
  - A new branch tracks `origin/integration/...`, so push with `git push -u origin <branch>`.
- **Commits:**
  - The first commit in a fresh worktree flips the shared `core.hooksPath` to the relative `.husky/_`. Restore it with
    `git -C /workspaces/finobo config core.hooksPath /workspaces/finobo/.husky/_`.
  - The pre-commit prettier (lint-staged) can rewrite files after the gates have passed. After every commit, check
    `git status --short` and `git ls-files --others --exclude-standard`, and re-test the committed tree.
  - Never commit in a worktree where an agent is still working, because lint-staged stashes its work.
- **Removing worktrees:** remove a finished agent worktree so its branch isn't locked. René couldn't check out a branch
  that was locked in a worktree.
- **Running tests:** `dotnet test --filter` runs zero tests in `apps/api`. Run the built test dll with `-class '*Name*'`.
  Warnings are errors: `dotnet build FinoboPlatform.slnx`.
- **Database:** export `FINOBO_APP_PASSWORD` before `pnpm dev:infra` or `pnpm dev:reset`, otherwise the API fails with
  28P01. The reset recreates the volume.
- **CI on stacked PRs:** CI sometimes doesn't fire on a stacked PR. Check `gh run list`. Don't dispatch a workflow
  yourself; tell René.
- **Mermaid:** never put `;` in a sequence message, and never use HTML entities in labels. Parse-check diagrams before a docs PR.

## 7. Implementer checklist (paste into every code brief)

- Read root `AGENTS.md` and `apps/api/AGENTS.md`, which has the layering rule. The backend is the only place for
  integrations. Every endpoint change updates the contract, `openapi.json` and Bruno in the same PR.
- **Comments are merge-blocking.** Comments say why only, in 1–2 lines. Keep XML docs minimal, document params only
  when they aren't self-evident, and never use `ConfigureAwait`.
- No `while (true)`: the loop condition is the exit condition. A formula or constant that repeats gets one shared
  helper, and no constant is copied with a drift test.
- New identifiers, config keys and DB names are English. No ban or test machinery for a plain rule.
- **External HTTP** follows the RådtilBolig transport shape: the transport owns the catch, and exactly one exception
  type leaves the HTTP layer. Prefer official Microsoft/Azure libraries (`Azure.Messaging.ServiceBus`,
  `Azure.Identity`) with managed identity and no connection strings. HubSpot has no official .NET SDK, so its client
  is hand-written. Say so in the PR.
- **Logging:** no identifiers in `ILogger` templates (email, name, phone, contact id, meeting id or time). Log lines
  reach Sentry as breadcrumb text the scrubber never sees. Log status, HubSpot `category` and phase only.
- **Secrets:** Key Vault names use `Section--Key` and are pinned in `VaultSecretNameTests`. A secret is either real
  or absent; when absent, a null client is used.
- **Tests:** follow the `testing` skill. Prove a behaviour by breaking it (`verify-by-experiment`) before you claim
  a test covers it.
- **Build for now (René, 2026-10-15):**
  - No code without a caller in the same PR, and no speculative retries, purges, stand-ins or options.
  - PRs of 300-700 lines including tests, one concern each.
  - If a task is bigger, you split it into Jira sub-tasks: the task gets a feature branch, and each sub-task gets a branch nested under it, chained when dependent.
  - `TryAdd*`, never scan `IServiceCollection`, one constant per external name, proportionate tests.
- **PR:** Conventional Commits, a draft PR into `integration/PLAT-596-hubspot-upload`, and the repo PR template.
  End the commit message with the attribution lines your session gives you.

## 8. Files in this folder

| File | What |
| --- | --- |
| `plan.md` | The plan (Danish): decisions §3, work order §4, `meeting_booking` sketch §4.3, sandbox §5, open questions §6 |
| `01-v4-hubspot-upload.md` | What v4 sends to HubSpot, with v4 file:line references |
| `02-mcp-sandbox-adgang.md` | How agents reach the sandbox |
| `03-dotnet-integrationspunkter.md` | Where the upload plugs into the .NET API |
| `04-levering-service-bus.md` | The Service Bus investigation (decision 2) |
| `05-double-booking-guard.md` | The double-booking cases and options (decision 10) |
| `06-husstand-gennemgang.md` | The household module deep dive for PLAT-651 (2026-10-21): architecture, gaps before HubSpot, module defects, questions HD1-HD6 |

Claude Code also loads the memory index automatically. The PLAT-596 entry there is
`plat596-hubspot-upload.md`; trust this file and `plan.md` over it.

## 9. State at the end of 2026-10-14 (second orchestrator)

History. §0 supersedes this.

| Slice | PR | State |
| --- | --- | --- |
| 1, PLAT-605 | #475 `feat/PLAT-605-hubspot-transport` | reviewed and fixed (`93611ce6`), docs page added (`7b78366c`); a round on René's own review is running |
| 2, PLAT-608 | #474 `feat/PLAT-608-service-bus-iac` | reviewed and fixed (`34fa2b6f`); action group for the alert being added |
| 3, PLAT-606 | #476 `feat/PLAT-606-hubspot-upload-contracts` | reviewed, fixed (`12190257`, `c503b3f1`); second review of the fix round running |

New tasks outside the slices: PLAT-611 (timeouts, one place) and PLAT-612 (X-Forwarded-For rate-limit bypass, against
`staging`). René's answers are in `plan.md` §6.

**Carry into the slice 4 brief:**
- Bind to `HubSpotUpload__ServiceBusNamespace` (hostname without scheme) and `HubSpotUpload__QueueName`; previews have neither and use `NullHubSpotUpload` (the in-process stand-in is gone).
- Queue: lock 1 min, TTL 7 days with dead-lettering on expiry, 6 deliveries. One expired message expires its whole session (only with an active listener).
- Set the processor's `MaxAutoLockRenewalDuration` above the backoff window, or the session is lost mid-backoff.
- Unverified: whether the 30-day DLQ purge (`DeleteMessagesAsync`) works with Data Receiver alone.
- The transport: add calls as one file plus a DI line; `AddPlatformHubSpot` is idempotent; Sentry's HTTP handler is off for the HubSpot client; keep identifiers out of every log template.
- The meeting stubs sit behind a Core port (slice 6/7a swap DI only); the error codes `in_progress` and `not_confirmed` exist.

**More gotchas:** agents share the session scratchpad, so give each its own subdirectory (slice 1 once overwrote slice 2's
PR body there). Forbid `pkill -f` by pattern in every brief: kill only PIDs the agent started.

**2026-10-15, slice 4 (#482, PLAT-609):** an external review raised five points. 1, 2 and 5 are fixed and pushed (`b3da0783`, CI green): the send waits on the send budget only and `IHubSpotUpload` takes no `CancellationToken`; a lost session lock or processor stop is caught in `ServiceBusSettlement` without an issue; one `FailureReason` helper, and the test double uses the production paths; a startup check requires `SendTimeout > 0`. René's decisions that day are in `plan.md` §6: PLAT-617 (one replica, before slices 5 and 8), tracking-id consent gating on the server (option b, built in #482), and `hs_marketable_status` measured as silently ignored. The sandbox rule in §4 changed: no heads-up, no cleanup.

## 9a. State on 2026-10-15 (restructuring into small PRs)

History. §0 supersedes this.

#482 (PLAT-609, about 4,250 lines) and #481 (PLAT-542, about 1,950 lines) were closed as too big. The decisions are in `plan.md` §4.2.1 and §6 (2026-10-15, restructuring and #488).

| Task | PR | State |
| --- | --- | --- |
| PLAT-540 feature branch `feat/PLAT-540-hubspot-initial-lead` | – | cut from the integration branch. Release it to dev only as a whole: PLAT-619 alone fills the queue with nothing reading it |
| PLAT-609 | #486 | Core port `IHubSpotUpload` with only `SubmitLeadAsync`, `NullHubSpotUpload`, `POST /onboarding/lead`. Base is the PLAT-540 branch, CI green |
| PLAT-619 | #487 | `FinoboPlatform.HubSpotUpload` with the Service Bus sender: maps contact and conversion only, never throws (warning plus `IIssueReporter`), registers via the `bool` `AddPlatformHubSpot` returns. `SendTimeout` fixed at 5 s, namespace validated at startup. Base is #486 |
| PLAT-622 | – | next: attribution, visit and the cookie-consent gate in `LeadWrite` |
| PLAT-618 | – | after that: processor, settlement and handler (first touch, call budget, one outcome type, no delivery layer). First to send real writes, so PLAT-617 lands before it |
| PLAT-542 | #488 | about 616 lines into the integration branch: GET slots from the availability page. The link must offer exactly one length (more is a warning plus 502), no cache, no circuit breaker, the 2-week window stays |
| PLAT-544 | – | next, chained on #488: per-call deadline and a 502 instead of a 500 for a malformed page |
| PLAT-543 | – | rebuilds the booking-info read and the setup with its caller |

- Moved out to build later: PLAT-620 (calculator event), PLAT-621 (dead-letter purge). Dropped until a refusal is seen: the rejected-property retry.
- New tasks: PLAT-617 (one replica, already recorded), PLAT-623 (drop the transport's duplicate-registration scan, after #487 and #488 merge), and a client-IP note on PLAT-612 (`IPAddress.TryParse` in `ClientIpResolver`).
- Draft PRs to `staging`: #483 (`hs_marketable_status` is ignored by HubSpot, recorded in the skill and `docs/hubspotSync`) and #484 (the agent guidance for the working rules in §7).
- **Open for René:** lead consent is not enforced for now. v4 refused a lead unless one checkbox was ticked (the terms and privacy text that includes consent to follow-up contact). René is aligning with the company on what to enforce and what to call it. Closest type found: `one_to_one`. The upload DTO dropped `Consents` and `UtmTerm`, because nothing reads them.
- Sandbox: René trims the `rbossen` link to one length (PLAT-602) before release-dev.
