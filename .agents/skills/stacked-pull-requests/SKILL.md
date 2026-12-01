---
name: stacked-pull-requests
description: Split one large feature across several PRs. Use when a change is too big for one PR, the user asks to stack or split PRs, or before any `gh stack` command.
---

# stacked-pull-requests

## When to use

- TRIGGER when: the user says "stack PRs", "stacked pull requests", "split into PRs", "break this into smaller PRs", "integration branch", or "this PR is too big"; about to run any `gh stack …` command; planning a feature that is too large for one reviewable PR.
- Pairs with the `pull-request` skill — that skill owns PR body format, title rules, and the draft-by-default policy, and they apply to **every** PR in a split. Pairs with the `git` skill for commit format and branch naming. This skill is the single source of truth for multi-PR topology and merge order; it overrides the stacked-PR sections in both.

## When to split

Split one feature across several PRs when it is too large to review in one. Signals: a diff over the size ceiling in the `pull-request` skill's size gate, more than one concern (two behaviours, or a behaviour plus a refactor), or a change that depends on work still under review.

Plan the split before writing code, not after.

Slice by behaviour, not by layer. Each slice is a working piece with its own callers, so the first slice may introduce a model with one field and the next slice widens it (`docs/conventions/code-principles.md`, *Models grow with their callers*). No slice adds a type, schema or field for a later one.

A single reviewable change does **not** get this treatment — it goes straight to a normal draft PR against `staging` per the `pull-request` skill. The machinery here is only worth it for a genuine multi-PR feature.

## Which model to use

| | **A — integration branch** (default) | **B — native stack** (`gh stack`) |
|---|---|---|
| PR bases | All slices target the integration branch | Chained: layer N+1 targets layer N; bottom targets `staging` |
| PRs touching `staging` | One ship PR (integration → `staging`) | Bottom layer, plus whatever merges with it |
| Slice merge order | Any order (parallel) or bottom-up (chained) | Bottom-up |
| Slice gate | Code-owner review + green CI (team practice, not enforced) | Code-owner review + green CI, per layer (enforced) |
| Rebase / sync | **Update branch** on the ship PR (merges its base in); manual slice rebase | Cascading, automated |
| Browser test | Preview the ship PR (René adds the `preview` label) and click through it there, before marking it ready | Preview the top layer's PR and test it there |
| Review gate | Every slice + the ship PR (full-feature diff) | Every layer |

### Integration branch by default

The integration branch buys the thing this team cares about most: a **real, merged, browser-testable state that exists before `staging`**. Slices land into it, René deploys a preview of its ship PR, and a human clicks through the whole feature there before a single line reaches `staging`. That end-to-end check on genuinely-integrated code is the point.

Every hop gets reviewed:

1. **Each slice** merges into the integration branch through a PR with **code-owner review + green CI**. That's team practice, not something GitHub blocks — see [What protects the integration branch](#what-protects-the-integration-branch).
2. The **browser-test gate** on the ship PR's preview, before the ship PR is marked ready.
3. **The ship PR into `staging`**, whose diff is the entire feature and spans both CODEOWNERS domains. This is the enforced gate: code-owner review and green CI, with no bypass for anyone.

Slices each carry their own Story or Task under the milestone epic (or a Subtask when the parent is a Story or Task), so per-slice review keeps each reviewable chunk small instead of collapsing the whole feature into one large ship-PR read.

### When to use the native stack instead (Model B)

Reach for `gh stack` when slices are **genuinely dependent** and you want the automated cascading rebase and per-layer code-owner gating that a native stack gives for free. It is the better tool when the chain is long and each layer strictly builds on the one below.

Confirm it's available before relying on it:

```bash
gh extension list | grep gh-stack   # installed?
gh stack view                        # errors if the feature isn't enabled here
```

If `gh stack` is unavailable, use Model A.

---

## Model A — Integration branch (default)

Every slice branches from the integration branch and targets it. Slices merge under code-owner review + green CI, the ship PR's preview is browser-tested, and one ship PR takes it to `staging` as a **merge commit** so the per-slice commits are preserved.

### Branch layout

```
staging
 └── integration/PLAT-111-<feature>          ← integration branch  (one ship PR → staging)
      ├── feat/PLAT-112-<slice-a>            ← slice branch → slice PR (base = integration)
      ├── feat/PLAT-113-<slice-b>
      └── …
```

- **Integration branch** — `integration/PLAT-<n>-<feature>`, cut from `staging`, carries the **milestone epic or parent Story** Jira key. Exactly **one ship PR** targets `staging`. The `integration/` prefix is required — the `integration history` ruleset keys off `integration/**`. A split task's integration branch may instead be cut from, and ship into, the feature's integration branch: see [One Jira task too big for one PR](#one-jira-task-too-big-for-one-pr).
- **Slice branches** — `feat/PLAT-<child>-<slice>`, one per reviewable chunk, keyed to its own Story or Task under that epic (or a Subtask when the parent is a Story or Task). Each slice PR targets the **integration branch**, never `staging` and never another slice branch.

### What protects the integration branch

GitHub enforces one thing on `integration/**`: the **`integration history`** ruleset blocks force pushes, for everyone, admins included. That also blocks **Update branch → Update with rebase**, which would rewrite history under live slice branches.

Nothing else is enforced. Anyone with Write access can merge a PR into an integration branch or push to it directly. That is deliberate:

- Everyone who can push to this repo has the Write or Admin role. Review and CI rules on integration branches would need a bypass for syncing `staging` in, and that bypass would cover every one of them, so the rules would block nobody.
- The enforced gate is the **ship PR into `staging`**: code-owner review and green CI, with no bypass for anyone. Nothing red reaches `staging`, and nothing a code owner has neither approved nor opened.

**Team practice for slices** (not enforced by GitHub):

- Every slice goes through a PR: draft, then ready for review, code-owner approval, green CI, squash-merge.
- Code owners are still requested automatically when the PR is marked ready (that comes from `CODEOWNERS`, not a ruleset), and CI still runs on every PR. Only the merge button isn't blocked.
- Direct pushes to an integration branch are for syncing its base in, nothing else.

The ruleset is repo infrastructure, maintained by a repo admin (see [Branch-protection config](#branch-protection-config-repo-admin)).

CI must trigger for PRs whose **base** is `integration/**`. GitHub Actions `pull_request` triggers fire regardless of base by default, so the existing CI workflows cover this — just don't restrict them to `staging` bases.

### Slice topology — parallel vs chained

Choose per feature:

- **Parallel (default).** Every slice branches from and targets the integration branch directly. Slices merge in **any order**, each reviewed independently. No `gh stack`. Rebase a slice onto the integration branch only when a real conflict appears. This is the natural fit for "merge everything in, then browser-test the whole thing."
- **Chained.** When slices genuinely depend on each other, run a native `gh stack` **whose bottom is based on the integration branch** (not `staging`), and merge bottom-up into it. Use this only for a real dependency chain; note that `gh stack`'s handling of a base other than the default branch is less battle-tested, so keep the chain short and verify `gh stack view` reflects the integration base.

Order still matters for dependencies: a slice that widens a model lands after the slice that introduced it, whether that ordering is enforced by a chain or just by merge sequence.

### One Jira task too big for one PR

Split the task into Jira sub-tasks when you plan the split. A task's wording ("build all of X") never justifies one big PR; splitting is the agent's job. The task then runs as Model A, with its sub-tasks as the slices:

- The task gets its own integration branch, `integration/PLAT-<task>-<kebab>`, keyed to the task and cut from whatever the task targets: `staging`, or the integration branch of the feature it belongs to.
- Each sub-task gets its own branch and PR, with the task's integration branch as base.
- Dependent sub-tasks chain: each is based on the previous sub-task branch and merges bottom-up.
- The task's integration branch goes to its base in one merge-commit ship PR, opened as a draft early. Into `staging`, that is [the ship PR](#the-ship-pr), browser-test gate included. Into an outer integration branch, the gate runs once, on the preview of the outer branch's ship PR.

### Workflow

```bash
# 1. Cut the integration branch from an up-to-date staging
git checkout staging && git pull
git checkout -b integration/PLAT-111-<feature>
git push -u origin HEAD

# 2. Cut each slice from the integration branch
git checkout integration/PLAT-111-<feature>
git checkout -b feat/PLAT-112-<slice-a>
# … commit, push …

# 3. Open each slice PR as a draft, base = integration branch
gh pr create --draft --base integration/PLAT-111-<feature> \
  --title "<type>(<scope>): <subject>" --body "…"   # full body per the pull-request skill
```

Each slice PR opens as a **draft** per the `pull-request` skill. A human marks it **Ready for review** when it's actually reviewable — that flip fires the CODEOWNERS request and is also what makes it mergeable (GitHub blocks merging a draft). The owner reviews, CI goes green, then it squash-merges in.

### Per-hop merge strategy

- **Slice → integration: squash.** Each slice becomes one clean Conventional Commit on the integration branch — no intra-slice WIP churn.
- **Sync → integration: merge commit** (**Update with merge commit**, or a local `git merge`). Preserves the merge topology so the next sync does not re-conflict the same commits. Never rebase or squash a sync.
- **Integration → `staging`: merge commit.** Preserves the per-slice commits on `staging`. (Chained-slice exception: a `gh stack` chain lands bottom-up per Model B; the squash-per-slice rule still gives one commit per layer.)

### Keeping the integration branch current

The integration branch is **shared** — slices are based on it — so **never rebase it**; that would rewrite history under live slice branches. Keep it current by **merging its base into it** when the base moves. The base is `staging`, or the outer integration branch for a nested task branch:

- **On GitHub:** on the ship PR (integration branch → its base), click **Update branch → Update with merge commit**. That merges the base into the integration branch in one step, and CI reruns on the ship PR.
- **With conflicts, or no ship PR yet:** merge locally and push. Direct pushes to integration branches are allowed.

```bash
git fetch origin
git checkout integration/PLAT-111-<feature> && git pull
git merge origin/staging            # the base; resolve conflicts locally
git push
```

Open the ship PR as a **draft** right after cutting the integration branch. That gives you the **Update branch** button. A draft runs no CI, so after a sync run it by hand: `gh workflow run ci --ref integration/PLAT-<n>-<kebab>` ([draft pull requests](../../../docs/build-infra.md#draft-pull-requests)). Keep it draft until the browser-test gate passes.

It's a mechanical merge. Syncing is the developer's own responsibility when their integration branch falls behind its base.

Slice branches (single-owner, short-lived) may rebase onto the integration branch to pick up a merged sibling, as long as no one else is based on that slice.

### Browser-test gate

The test surface is the **ship PR's preview** in dev, built from the integration branch's tip: a web app, and an API of its own when the feature changes the API (a database of its own when it changes the schema) ([preview deployments](../../../docs/build-infra.md#preview-deployments)). Dev itself runs only what `staging` runs, so it never shows an unmerged feature.

1. Merge each slice into the integration branch (marked ready, code-owner approved, CI green).
2. After the last slice is in, verify the integration branch is green locally too (`pnpm typecheck`, `pnpm lint`, `pnpm test`, `pnpm format:check`).
3. **Ask René to add the `preview` label to the ship PR.** Every later push to the integration branch updates the preview by itself. An agent adds it only when René asks; `.claude/hooks/command-guard.mjs` asks the user before any `preview` label. Dev holds five previews with an API of their own at most, and a sixth is refused with the five named.
4. **Browser-test the preview**, on the VPN: click through the whole feature. Today this is a manual QA pass; automated E2E will layer in on top of it later. If anything merges into the integration branch afterwards, wait for the preview's comment to show the new commit before testing. A preview has no Entra mail router, so check the router on dev once the ship PR has merged.
5. Only then open / mark ready the ship PR.

### The ship PR

- One PR, **base `staging`, head the integration branch**, opened as **draft** per the `pull-request` skill.
- Its diff is the whole feature — the **final review gate**, and the only one GitHub enforces for Model A. It spans both CODEOWNERS domains, so it draws code-owner review from the right owner(s): a check that the integrated whole holds together, on top of the per-slice reviews each chunk already had.
- Mark it ready only after the browser-test gate passes. Merge as a **merge commit**.
- Body carries a disclaimer and the reason it's split this way:

```markdown
> **Integration branch for `PLAT-111-<feature>`.** Slices merged in and browser-tested on this PR's preview. Merge as a **merge commit** to preserve slice history.
```

Slice PR bodies disclaim their base:

```markdown
> **Part of `integration/PLAT-111-<feature>`.** Slice **2/N**. **Do not merge to `staging`** — merges into the integration branch. Add merge order only if a dependency requires it.
```

### Do

- Name the integration branch `integration/PLAT-<n>-<feature>` — the `integration/` prefix is what the `integration history` ruleset matches.
- Open slice PRs with `--base` the integration branch, as drafts; mark each ready for its code-owner review, then squash-merge it in.
- Keep the integration branch current with **Update branch → Update with merge commit** on the ship PR, or a local `git merge` of its base and push.
- Ask René to deploy the ship PR's preview, and browser-test it there before marking the ship PR ready.
- Merge the ship PR as a **merge commit**.

### Do not

- Let a slice PR target `staging`, or chain slice bases outside an explicit `gh stack` (that's Model B).
- Push feature work straight onto the integration branch — slices go through a PR with code-owner review.
- Merge a slice without code-owner approval and green CI. GitHub won't stop you; the team practice does.
- **Squash** a sync — use merge commit only, or the next sync re-conflicts.
- Merge a slice while it's still a draft — GitHub blocks it, and CODEOWNERS hasn't been pinged yet.
- Mark the ship PR ready before the browser-test gate passes.
- Add the `preview` label yourself as an agent — ask René to add it.

---

## Model B — Native stack (`gh stack`)

Public preview. See [Stacked pull requests](https://docs.github.com/en/pull-requests/how-tos/stacked-pull-requests) and [About stacked PRs](https://docs.github.com/en/pull-requests/get-started/about-stacked-prs). Use for genuinely dependent slices where the automated cascading rebase and per-layer code-owner gating earn their keep.

### Branch layout

Each layer targets the branch below it. The bottom layer targets the **trunk** (`staging`):

```
   ┌── feat/PLAT-114-edit-loan    → PR #3 (base: feat/PLAT-113-list-loans)   ← top
  ┌── feat/PLAT-113-list-loans    → PR #2 (base: feat/PLAT-112-create-loan)
 ┌── feat/PLAT-112-create-loan    → PR #1 (base: staging)                    ← bottom
staging (trunk)
```

Each PR shows only its own layer's diff. GitHub renders a **stack map** in the merge box so reviewers can see where the layer sits and jump between layers.

**Order layers by dependency:** if code in one layer depends on code in another, the dependency must live in the same layer or a lower one. Each layer is a behaviour, per [When to split](#when-to-split): the bottom one introduces the model, and a layer above widens it when it needs more.

### Setup

```bash
gh extension install github/gh-stack   # once per machine
```

Stack metadata lives in `.git/gh-stack` — local only, never committed. The extension enables `git rerere` automatically so conflict resolutions survive repeated rebases.

### Workflow

```bash
# 1. Start the stack on staging (pass --base explicitly; it defaults to the repo's default branch)
gh stack init --base staging feat/PLAT-112-create-loan
# … commit the bottom layer …

# 2. Add layers on top — must be run from the topmost branch
gh stack add feat/PLAT-113-list-loans
# … commit …
gh stack add feat/PLAT-114-edit-loan
# … commit …

# 3. Push every branch, then open/update the linked PRs
gh stack push
gh stack submit --draft

# 4. Inspect
gh stack view
```

`gh stack sync` does fetch + rebase + push + PR-state sync in one step. Use `gh stack up` / `down` / `top` / `bottom` to move between layers.

### Keeping the stack rebased

A stack must keep a **fully linear history between every branch** to be mergeable. It loses linearity when the trunk moves ahead or when you amend a lower layer.

- Local: `gh stack rebase`, then `gh stack push`.
- On GitHub: click **Rebase stack** in the merge box for a server-side cascading rebase.

Never force-push a shared layer branch without telling anyone reviewing it.

### Opening the PRs

- Use `gh stack submit --draft`. Do not hand-craft `gh pr create` per layer — that breaks the chain. To fold pre-existing PRs into a stack, use `gh stack link`.
- Every layer opens as **draft**, per the `pull-request` skill's draft-by-default policy.
- Each layer gets a full PR body from the `pull-request` skill, scoped to **that layer**.
- Map each layer to its own Story or Task under the milestone epic (or a Subtask when the parent is a Story or Task). The bottom layer, or the milestone epic or parent Story, carries the parent key.

```markdown
> **Stack:** Layer **2/3** — [#21](…) → **#22** → [#23](…). Merges bottom-up.
```

### Rules, CI, and merge order

Branch protection and required checks are evaluated against the **bottom PR's base** (`staging`) and enforced on **every** layer, including mid-stack layers — so unlike Model A, native-stack slices get **per-layer code-owner review** for free. CODEOWNERS approval is required per layer.

In GitHub Actions, `github.base_ref` on a stacked pull request is the **stack
trunk**, not the branch the pull request directly targets. Gates that judge one
layer's diff — such as `contracts-check`'s breaking-change step — must use
`github.event.pull_request.base.sha` (the layer below) instead of
`github.base_ref`.

Merges go **bottom-up**:

1. Merge the bottom PR to land just that layer. Remaining layers rebase automatically and the next one re-targets `staging`.
2. Merge a mid-stack PR to land it plus everything below it.
3. Merge the **top** PR to land the entire stack at once.

### Do / Do not

- **Do** chain bases correctly (layer N+1 targets layer N; only the bottom targets the trunk), keep all branches in the same repo, rebase when the trunk moves, leave every layer draft until a human marks it ready.
- **Do not** target `staging` from a mid/top layer, hand-edit PR bases, merge top-down or skip a layer, commit `.git/gh-stack`, or use GitHub Desktop for stack operations.

---

## Branch-protection config (repo admin)

Integration branches carry one repository ruleset, `integration history`, on `refs/heads/integration/**`. All protected branches use rulesets (see [docs/build-infra.md](../../../docs/build-infra.md#branch-contract)); the `staging` rulesets must not be copied onto `integration/**`. This is repo infrastructure — a repo admin applies it once. Canonical JSON lives in [`.github/rulesets/`](../../../.github/rulesets/).

Recreate it:

```bash
gh api --method POST repos/Finobo-Group-ApS/finobo-monorepo/rulesets \
  --input .github/rulesets/integration-history.json
```

Then delete any leftover classic `integration/*` branch-protection rule (GraphQL `deleteBranchProtectionRule` or Settings → Branches). Classic protection and rulesets stack — the stricter rule wins, so both must not coexist.

Don't add review or required-CI rules to `integration/**`. **Update branch** pushes a brand-new merge commit with no CI results, so those rules would reject every one-click sync, unless people can skip them. Everyone who can push has the Write or Admin role, so a bypass would cover all of them and the rules would block nobody. Review and green CI are enforced on the ship PR into `staging` instead.

Branch deletion is not restricted by this ruleset. The repo-wide **"Automatically delete head branches"** setting removes the integration branch when the ship PR merges, or an admin deletes it explicitly.

---

## Transitional compat (mid-stack builds)

Every branch builds independently, so a slice that removes a shared export before its consumers are updated will break that branch's CI.

Keep a **temporary shim** in the slice that removes the export, and delete the shim in the slice that migrates the last consumer — never in an earlier one.

## Checklist

- [ ] Model A (integration branch) used unless slices are genuinely dependent — then Model B (`gh stack`), stated in the ship PR body.
- [ ] Integration branch named `integration/PLAT-<n>-<feature>`, cut from an up-to-date `staging`, carrying the milestone epic or parent Story key; a split task's branch carries the task key and is cut from what the task targets. Each slice is keyed to its own Story or Task under that epic (or a Subtask when the parent is a Story or Task).
- [ ] The `integration history` ruleset is in place (Model A).
- [ ] Slice topology chosen (parallel by default; chained only for real dependencies) and dependencies sit at or below what needs them.
- [ ] Every PR opens as **draft** and is marked ready before merge; slice PRs target the integration branch, and each integration branch has one ship PR into its base.
- [ ] Every PR has its own Conventional Commits title and filled body per the `pull-request` skill, scoped correctly.
- [ ] Integration branch kept current by merging its base in (**Update branch → Update with merge commit**, or local merge and push; never rebased); slices squash-merge in.
- [ ] Ship PR previewed by René and **browser-tested** there before it is marked ready.
- [ ] Ship PR merged as a **merge commit** to preserve slice history.
- [ ] Each branch builds on its own, with a shim if it removes an export its consumers still need.
