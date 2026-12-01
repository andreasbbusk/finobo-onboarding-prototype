---
name: git
description: Commit, branch and build-gate rules. Use before any `git commit`, `git push` or branch creation, or when the user says commit, push or ship this.
---

# git — commit, push and branch conventions

## When to use

- Opening the PR itself belongs to the `pull-request` skill; splitting work across PRs to `stacked-pull-requests`. Apply the pre-finalize checklist before reporting any commit or push done.
- TRIGGER when: about to run `git commit` or `git push` via Bash; the user says "commit", "push" or "ship this"; staging files in preparation for a commit; creating a branch.
- SKIP: amends the user has explicitly requested; commits on throwaway/scratch branches the user named as such; pure documentation typo fixes already on a PR-ready branch. Doc/skill-only branches (§8 exception) skip the Jira-key requirement but follow every other rule here.

This skill layers on top of the Claude Code system prompt's git rules (HEREDOC bodies, no `--amend` of published commits, no `--no-verify`, no force-push to `main`, the `Co-Authored-By` footer, the `gh pr create` template). It encodes the repo's conventions: Conventional Commits, the build gate and branch hygiene.

## 1–4. Commit message format

Conventional Commits: commitlint (`commitlint.config.js`) checks every commit in the `commit-msg` hook, including §6's `!` / `BREAKING CHANGE:` pairing and the commonest non-imperative first words, and the `repo-title` workflow checks the PR title. Left to you: an imperative subject ("add", not "added"), and a scope only when it sharpens the message, taken from the vocabulary in `git log`.

## 5. Body & footers

- Write a body whenever the *why* isn't obvious from the subject; wrap it at ~72 columns.
- Reference issues with `Refs PLAT-N` (the Jira ticket) or `Closes #N` (auto-closes on merge).
- The `Co-Authored-By:` footer is added by the Claude Code system prompt — do not restate it here; trust the system prompt.

**Worked example:**

```
feat(auth): forward invite webhook to identity provider

The signup webhook now posts to the identity provider's
invitation endpoint with a constant-time-verified shared
secret, so the provider owns the welcome email and the
password-set flow.

Refs PLAT-12
```

Note how the body explains the *why* (provider owns identity email + flow) and the *trust boundary* (constant-time secret), not the *what* (which the diff shows).

## 6. Breaking changes

Only a breaking commit may fail the build, and it carries both a `!` (`feat(api)!: drop /v1 endpoints`) and a `BREAKING CHANGE: <explanation>` footer. Enforced by commitlint (`breaking-change-marked`): one without the other is rejected.

## 7. Pre-commit gate

Before running `git commit`:

1. **Build / test.** `pnpm build && pnpm typecheck && pnpm lint && pnpm test`, plus `dotnet build` and `dotnet test` for a backend change, must pass unless §6 applies.
2. **Code principles.** Check every staged file, whatever its type, against "Code principles" in the root `AGENTS.md`. If `.ts` / `.tsx` is staged, also run the `code-principles-typescript` skill's checklist on it; if `.cs` is staged, `code-principles-csharp`'s.
3. **Secret scan.** Enforced by the pre-commit hook and CI's `repo-conventions` (`scripts/check-secrets.mjs`: secret-bearing file names, inline JWTs and HubSpot, Resend, Sentry and Anthropic keys; not gitleaks, so a key with no known prefix gets through). Per-developer env files are gitignored — never stage them.

## 8. Branch hygiene

- Never commit directly on `staging`, the default branch: enforced by the pre-commit hook. Create `<type>/<PROJECT>-<n>-<short-kebab-summary>` first — e.g. `feat/PLAT-42-oauth-pkce`, `chore/MARKETING-15-marketing-branch-guard`.
- Every branch carries a `PLAT-<number>` or `MARKETING-<number>` Jira key (CI's `repo-conventions`; in Claude Code, `.claude/hooks/jira-branch-guard.sh`). No issue yet: search Jira before creating one (the `jira` skill's Search before create).
  - **Exception:** a doc/skill-only branch (every change inside `docs_only_re` in `.claude/hooks/jira-branch-guard.sh`) needs no key and is named `<type>/<short-kebab-summary>`. If it grows to touch app or infra code, get a key before continuing.
- Format enforced by `.github/scripts/branch-name.sh`, which the `jira-branch-guard.sh` hook and CI's `repo-conventions` job run.
- **Integration branches** (multi-PR splits, see §9) use the prefix `integration/` — `integration/PLAT-<n>-<short-kebab>`, keyed to the **milestone epic or parent Story**. The prefix is load-bearing: the `integration history` ruleset (no force pushes) targets the `integration/**` pattern, so do not name one `feat/…`.

## 9. Stacked PRs

Splitting a feature across several PRs: the `stacked-pull-requests` skill owns it, including the
`integration/PLAT-<n>-…` branch names. Every rule in this skill still applies to each branch and commit.

## 10. Push policy

- First push of a branch: `git push -u origin HEAD`.
- Subsequent pushes: verify upstream tracking with `git rev-parse --abbrev-ref --symbolic-full-name @{u}` before pushing.

## 11. PR creation

The `pull-request` skill owns everything about opening a PR: title, body, base branch and the
draft-by-default policy. Read it before `gh pr create`.

## Pre-finalize checklist

Run this before reporting a commit / push / PR task done:

- [ ] Subject is imperative (commitlint rejects only the commonest past-tense and -s forms).
- [ ] Build / fast tests passed — or the commit is breaking per §6 (commitlint enforces the `!` / `BREAKING CHANGE:` pairing).
- [ ] Every staged file checked against root `AGENTS.md` "Code principles"; plus the `code-principles-typescript` checklist if `.ts` / `.tsx` was staged, `code-principles-csharp` if `.cs` was.
- [ ] On a `<type>/<PROJECT>-<n>-<short-kebab>` branch (the pre-commit hook refuses `staging`).
- [ ] If opening a PR: the `pull-request` skill was followed (it holds the draft policy).
- [ ] If stacking: the `stacked-pull-requests` skill was followed.

If any item fails, fix it before declaring done.
