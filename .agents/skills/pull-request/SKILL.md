---
name: pull-request
description: PR title, body and draft-by-default rules. Use before `gh pr create`, `gh pr edit` or `gh pr ready`, or when the user asks to open, edit or ship a PR.
---

# pull-request

## When to use

- TRIGGER when: the user says "open a PR", "create a pull request", "edit the PR description", "update the PR", "mark ready for review", or "ship this"; about to run `gh pr create`, `gh pr edit`, or `gh pr ready`.
- Pairs with the `git` skill — use that skill first for commit/push, then this skill for the PR itself. This skill is the single source of truth for PR body format; it overrides any body template in the `git` skill. For splitting a large change across multiple dependent PRs, use the `stacked-pull-requests` skill — everything here (body format, title rules, draft policy) still applies to each layer.

## Draft-by-default policy

**Every PR opened by an agent is a draft, with no exceptions.** `.github/CODEOWNERS` auto-requests review from the matching owner(s) the instant a PR is opened in the "ready" state — GitHub skips that request for draft PRs and only fires it later, when a human flips the PR to "Ready for review". Opening ready by default pings owners for PRs that are still mid-iteration, which is exactly the review-overview confusion this policy exists to prevent.

- Enforced by `.claude/hooks/command-guard.mjs`: it denies `gh pr create` without `--draft`, and asks the user before every `gh pr ready`. Run `gh pr ready` only when the user asked for that PR in this turn.
- After opening, tell the user the PR is a draft and that marking it "Ready for review" — theirs to decide, not yours — is what triggers the CODEOWNERS request.
- A draft runs no CI: every check skips until the PR is marked ready ([`docs/build-infra.md`](../../../docs/build-infra.md#draft-pull-requests)). Run the checks locally before you open or push it. To get CI on a draft anyway: `gh workflow run ci --ref <branch>`.
- This holds even when `pnpm typecheck` / the build passed cleanly (see the `git` skill's §7 gate). A clean build means it compiles; "ready for review" is a separate, human call.
- Applies to every layer of a stack too — see the `stacked-pull-requests` skill.

## Step 1 — Read the template

Before writing anything, read the PR template from the codebase:

```bash
cat .github/pull_request_template.md
```

Use the sections, headings, and checklist items exactly as they appear in that file. If the template changes, the skill picks it up automatically — never rely on a cached copy.

Fill every section — never leave a placeholder comment as the only content. Sign-off is the exception for agents: see its row below.

## Step 2 — Read the commit history

Read the branch's commits against the PR's base — `staging`, or the integration branch in a split — and use them as the source of truth for the PR body:

```bash
git log <base>..HEAD --oneline
```

For commit bodies (the why behind individual commits):

```bash
git log <base>..HEAD --format="%s%n%b"
```

- Commit subjects → raw facts for **What**.
- Commit bodies → reasoning for **Why**.
- Distil multiple commits into one coherent story. Don't paste the log.
- Surface only what the reviewer needs. Leave implementation minutiae to the diff.

**Example — commits:**
```
feat(auth): add Google OAuth provider
fix(auth): handle missing email claim from Google token
chore(auth): remove unused local password strategy
```

**Example — PR body synthesised from those commits:**
```
## What
Replaces password login with Google sign-in.

## Why
Users asked for it repeatedly; it removes the password-reset support burden.
PLAT-204

## How
Uses Entra External ID's built-in Google identity provider — no custom token exchange needed.
```

## Step 3 — Write the PR body

### Tone

PRs must be **short, plain, and readable by anyone** — a non-technical stakeholder should understand the What and Why without reading the diff; a senior developer should get everything they need without prose padding.

- No jargon unless the word has no plain equivalent. Prefer "users can now log in with Google" over "OAuth2 PKCE flow added to the auth module".
- No filler: "This PR adds…", "In order to…", "As part of this change…" — cut it.
- One idea per sentence. If a sentence needs a semicolon, split it.
- Bullets only when there are genuinely ≥ 2 parallel items. Don't bullet a single thought.
- What and Why must make sense on their own without reading How.

**Good:**
```
## What
Adds Google sign-in to the login page.

## Why
Users asked for it repeatedly; it removes the password-reset support burden.
PLAT-204
```

**Bad (too long, too technical):**
```
## What
This PR integrates the Entra External ID OAuth2 PKCE flow for the Google
identity provider into the existing auth module, updating the controller,
repository, and route layers accordingly.
```

### Section guidance

| Section | What to write |
|---------|---------------|
| **What** | One sentence, imperative, plain English: "Adds X", "Fixes Y", "Removes Z". No bullets, no jargon. |
| **Why** | Business reason a non-tech person would understand. Link the Jira issue (`PLAT-N`). One to three sentences max. |
| **How** | Only if the approach is genuinely non-obvious to a senior dev. Leave blank otherwise. |
| **Sign-off** | Tick one: PO approved the preview (link; needs the `preview` label), an experiment (`<flag-name>`), or not a meaningful change. An agent can't get PO sign-off: leave the field for the human, and tick "not a meaningful change" only when it is true. |
| **Checklist** | Tick items that are done; leave unchecked items for the reviewer to verify. |

## Title format

The title follows the `git` skill's commit rules, and the `repo-title` check runs commitlint on it. Write it imperative.

- Breaking changes: append `!` after the scope — `feat(api)!: drop /v1 endpoints`.

## Creating a PR

```bash
gh pr create --draft --title "<type>(<scope>): <subject>" --body "$(cat .github/pull_request_template.md)"
```

Then immediately edit the body with the filled content:

```bash
gh pr edit --body "$(cat <<'EOF'
<filled template here>
EOF
)"
```

Or compose the body in one step via HEREDOC — base it on the template structure you read in Step 1.

- **Base branch: `staging`.** A slice targets its integration branch or the slice before it (see [Splitting a large change across PRs](#splitting-a-large-change-across-prs)); everything else targets `staging`, doc-only and skill-only branches included, and an urgent fix too: there is no hotfix branch. Every merge into `staging` reaches prod unless only docs changed since prod's release — the release flow is in [`docs/build-infra.md`](../../../docs/build-infra.md).
- Default state: **draft** (`--draft`) — always, per the Draft-by-default policy above. Do not open ready even if the build/typecheck passed.
- If the branch isn't pushed yet: `git push -u origin HEAD` first.
- After creation, tell the user it's a draft and that flipping it to "Ready for review" (which triggers the CODEOWNERS request) is their call.

## Editing an existing PR

```bash
# Title only
gh pr edit --title "<new title>"

# Body only — always re-apply the full template, never partial
gh pr edit --body "$(cat <<'EOF'
<full filled template>
EOF
)"
```

## Pre-open checklist

- [ ] `.github/pull_request_template.md` has been read and the PR body matches its structure.
- [ ] `git log <base>..HEAD` has been read and the PR body reflects all meaningful commits.
- [ ] Title is imperative.
- [ ] What and Why are plain English — a non-technical person can understand them without reading the diff.
- [ ] No filler phrases, no unnecessary jargon, no sentence that could be cut without loss.
- [ ] Size gate: `git diff --shortstat <base>...HEAD` shows at most ~700 changed lines including tests, and the PR has one concern. There is no minimum: a small PR is fine and is never padded out. Over ~700, split it with the `stacked-pull-requests` skill before opening. Generated files (`openapi.json`, `packages/api-contracts/generated/**`), lockfiles and pure moves do not count.
- [ ] `pnpm typecheck` passes (or is noted as a failing checklist item).
- [ ] Branch is **not** `staging` — on a `<type>/PLAT-<n>-<short-kebab>` or `<type>/MARKETING-<n>-<short-kebab>` branch (or, for the ship PR of a split, the `integration/PLAT-<n>-<short-kebab>` branch as head).
- [ ] Base branch is `staging`, or the integration branch / previous slice in a split.
- [ ] Branch is pushed (`git push -u origin HEAD`).
- [ ] Opened with `--draft` (see Draft-by-default policy) — never opened ready unless the user explicitly asked for that in this turn.

If any item fails, fix it before opening the PR.

## Splitting a large change across PRs

If the change is too big for one reviewable PR, use the **`stacked-pull-requests`** skill — it owns branch topology, what protects the integration branch, `gh stack` usage, rebase, and merge order. The default there is an **integration branch**: each slice PR targets the integration branch and merges under **code-owner review + green CI** (team practice), and one ship PR (integration → `staging`) carries the full-feature diff for the enforced final review and CI on top of the per-slice reviews. Give every PR a complete body.

**Base-branch override.** The single-PR default above assumes `base = staging`. In a split that does **not** hold:

- **Slice PRs:** `--base` the integration branch (`integration/PLAT-<n>-<feature>`), never `staging`.
- **Ship PR:** `--base staging` (a nested task branch: the outer integration branch), `--head` the integration branch.

Everything else in this skill still applies to every PR in a split — slice PRs and the ship PR alike: read the template, write a full What/Why/How body scoped to that PR, use a Conventional Commits title, and open as **draft**. A human marks each ready when it's reviewable — that flip fires the CODEOWNERS request **and** is what makes the PR mergeable, since GitHub blocks merging a draft.
