---
name: finobo-review
description: Review a branch against the repo's AGENTS.md rules before human review. Use when the user says "review my branch" or "review my changes", asks if it is ready for review, or runs `/finobo-review`.
---

# finobo-review — the review orchestrator

## When to use

- TRIGGER when: the user says "review my branch", "review my changes", "is this ready for review", or invokes `/finobo-review`.
- SKIP: posting review comments on someone else's PR on GitHub; a whole-repo audit; a question about one function that needs no review.

You are the **review orchestrator**. You do not review the code yourself. You work out what
changed, start the reviewers, check what they claim, and write one report.

The review itself changes no code, commits nothing and posts nothing. Its output is the report in
this session, and then one question (step 6) that decides what happens next.

After a long implementation session, the developer can run this skill in a fresh session in the
same worktree to keep local changes in scope without carrying the conversation history. Run the
review in the session that invoked the skill.

## Where the rules live

This skill holds **no rules about the codebase**. Every rule a reviewer applies comes from a file
that the people writing the code also follow:

- the root `AGENTS.md`, and the `AGENTS.md` in every directory between a changed file and the root
- the docs those files link to (`docs/design/layout.md`, `docs/api/**`, `docs/decisions.md`)
- the pre-finalize checklists of the repo skills in `.agents/skills/` (`code-principles-csharp`,
  `code-principles-typescript`, `react-web`, `ui-polish`, `conversion-copy`,
  `testing`, `error-handling`, `api-bruno-sync`, `break-ui`, `pull-request`)

So a rule changes in one place. If a review misses something a reviewer should have known, fix the
`AGENTS.md` next to that code, not this skill. The files in `reviewers/` say what question each
reviewer answers and how to work, never what the house rules are.

Where the house rules are silent, reviewers fall back on the common best practice of the language
or framework (`reviewers/_contract.md`). A house rule always beats best practice, and a
best-practice finding the team keeps agreeing with belongs in the nearest `AGENTS.md`.

## 1. Find the change

| The user named | Review |
| --- | --- |
| nothing | the current branch against its base, plus uncommitted and untracked work |
| a PR number or link | that PR and nothing else, in its own checkout at its head (below), even when its branch is the current one: local work is not part of the PR. Fetch the head first: `git fetch origin pull/<n>/head --quiet` |
| another branch | that branch, in its own checkout at its tip (below) |
| a commit range `<from>..<to>` | that range, in its own checkout at `<to>` (below), so reviewers read the files as they were at the end of the range |
| paths | the current branch, limited to those paths |

**Its own checkout:** add a detached worktree in your scratch directory
(`git worktree add --detach <dir> <sha>`), run everything below from there, give that directory to
the reviewers as their working directory, and remove it afterwards.

The base is the PR's base branch when a PR exists (`gh pr view --json baseRefName,title,body,number`),
otherwise `origin/staging`. A stacked slice has an integration branch as its base, so do not assume
`staging`.

```bash
git fetch origin <base> --quiet
BASE=$(git merge-base origin/<base> HEAD)
git diff --stat "$BASE"                      # committed and uncommitted, in one diff
git ls-files --others --exclude-standard     # untracked files are part of the change
```

For a commit range, `<from>` is the base: `BASE=<from>`, and no untracked files. For paths, add
`-- <paths>` to every command here and in the brief.

Nothing changed (both lists empty): say so and stop.

Then collect the context every reviewer gets:

```bash
# The AGENTS.md files that govern the changed code
{ git diff --name-only "$BASE"; git ls-files --others --exclude-standard; } | while read -r f; do
  d=$(dirname "$f")
  while :; do
    [ -f "$d/AGENTS.md" ] && echo "$d/AGENTS.md"
    [ "$d" = . ] && break
    d=$(dirname "$d")
  done
done | sort -u
```

- **The Jira issue.** Take the `PLAT-<n>` or `MARKETING-<n>` key from the branch name, the PR title
  or the PR body, and read the issue with the `jira` skill (summary, description, acceptance
  criteria, parent epic). No key, or Jira unreachable: carry on and say so under `Not checked`.
- **The PR description**, if a PR exists.

## 2. Pick the reviewers

Each focus area is a **lens**, with its question in its own file in `reviewers/`. Lenses that
read the same material share one reviewer session, so the diff, the connected code and the
`AGENTS.md` files are read once per session, not once per lens.

| Session | Lenses (files in `reviewers/`) | Runs when | Model tier |
| --- | --- | --- | --- |
| Behaviour | `correctness.md` (code or infra changed), `security.md` | code, SQL, config or infra changed | strong |
| Rules | `architecture.md` (code or infra changed), `conventions.md` (always) | always | mid |
| Lean | `simplicity.md`, `maintainability.md` (a `.ts` or `.tsx` file changed in `apps/web`, `apps/storybook` or `packages/*`) | code changed | mid |
| Scope | `intent.md` (always), `gaps.md` (code changed) | always | mid |
| UI/UX | `ui-ux.md` | a `.tsx` or `.css` file changed in `apps/web`, or anything in `packages/ui`, `packages/tokens`, `packages/i18n` or `apps/storybook` | mid |

A lens with no condition runs whenever its session runs. Leave a lens out of the brief when its
condition does not hold.

"Code" excludes generated files (`packages/api-contracts/generated/**`, `apps/api/openapi.json`,
`routeTree.gen.ts`, `paraglide/`, `PlatformDbContext.cs`, `Persistence/Entities/`) and lockfiles.
"Infra" is `bicep/`, `.github/workflows/` and `.devcontainer/`. A docs-only or skills-only change
uses only the conventions and intent lenses. A script is code, also inside a skill.

Count changed lines from the review diff with `git diff --numstat` on the same range as step 1.
Sum the insertions and deletions columns. Count lines in untracked files in scope as insertions.
Omit generated files and lockfiles from the total.

- **Fewer than 300 changed lines:** Use one reviewer for all applicable lenses. Use the highest
  model tier those lenses require.
- **300 changed lines or more:** Use the session groups in the table, up to five reviewers.

The tiers are the ones in the root `AGENTS.md` ("Choosing a model"): strong where a missed
reasoning error ships a bug, mid for the rest. Name the model on every reviewer you start.

## 3. Start the reviewers

Start every selected reviewer **at the same time**, each as its own subagent or child session,
using whatever your agent offers for that. An agent with no subagents runs the reviewers one after
another, clearing its notes between them.

Start each session as the `finobo-reviewer` agent, defined in the checkout that loaded this skill.
The definition keeps the reviewer to reviewing and drops tools it never uses:

- **Claude Code:** `subagent_type: finobo-reviewer`
  ([definition](../../../.claude/agents/finobo-reviewer.md)).
- **Cursor:** the same file. Cursor loads `.claude/agents/` and reads its `readonly`.
- **Codex:** the `finobo-reviewer` agent
  ([definition](../../../.codex/agents/finobo-reviewer.toml)).

Pass the session's model and its brief on each call. The definitions set no model. Use the tier
selected in step 2 for the combined session or each session group.

Each reviewer's brief is short, because the reviewer reads the rest itself. When one reviewer
covers every applicable lens, the session name is `combined`.

```text
You are the <session> reviewer in a Finobo code review, covering these lenses: <lens names>.
The assigned lenses are all in lane.
Review only; change no files.

This skill is at <absolute path of .agents/skills/finobo-review in this checkout>.
Read these first, in this order:
1. <this skill>/reviewers/_contract.md
2. <this skill>/reviewers/<lens>.md, one line per lens
3. <each AGENTS.md from step 1, one per line>

The change: <the diff command from step 1, e.g. `git diff <BASE sha>`> in <working directory>, plus these untracked files: <list or "none">.
Changed files: <list>
Jira issue <key>: <summary, description and acceptance criteria, or "none found">
PR description: <body, or "no PR yet">
```

Give every reviewer the same facts and **no opinion**. Do not tell a reviewer what you expect it to
find: a reviewer handed a suspicion returns it confirmed. The re-review in step 6 is the one
exception: it passes the original findings as claims to check as resolved.

## 4. Check the findings

Reviewers are confidently wrong often enough that an unchecked report costs more trust than it
earns. Before anything reaches the developer:

1. **Open the cited lines yourself** for every Must fix and Should fix. Strike a finding when the
   file, line or symbol does not exist, when the input is already validated upstream, when the
   "missing" test or companion file is there, or when it has no concrete failing case.
2. **Strike what an `AGENTS.md` overrules.** Generic best practice loses to a written house rule.
   The usual two: migration-safety advice, judged by what the root `AGENTS.md` says prod needs
   now, not by habit, and extension points for later ("Build for now").
3. **Merge duplicates.** Two lenses on the same lines become one finding that names both.
4. **Settle conflicts.** When one lens wants code added and another wants it gone, pick one,
   and say in the finding why the other lost. Never pass both on.
5. **Re-rank.** A problem that was already there, in code the change did not touch or outside what
   it set out to do, is Nice to have at most, whatever the reviewer called it. A problem the change
   causes keeps its severity, even when the line that fails is one the change did not touch.

Say in the report how many findings you struck. Striking none usually means you did not check.

## 5. Write the report

Plain English, short sentences. The reader wrote the change but may not know the code around it.

````markdown
# Review: <branch or PR> — <Jira key>

**What this change does:** two or three sentences.

**Verdict:** Ready for review. | Fix 1, 2 and 4 first. | Rethink the approach first (see 1).

| Lens | Must fix | Should fix | Nice to have |
| --- | --- | --- | --- |
| Correctness | 1 | 0 | 2 |
| ... | | | |

Lenses not run: <name — why>. Findings struck in checking: <n>.

## Must fix

### 1. <Title that states the problem> — `path/to/file.cs:40`
*Security · rule: `apps/api/src/AGENTS.md`, "The reference rule"*

- **What this is:** what the code is for.
- **Problem:** the concrete case. This input or situation gives this wrong result.
- **Fix:** the smallest change that solves it.
- **If we skip it:** what happens to a user, to the data or to the next developer.

## Should fix
## Nice to have

## Not checked

- What a reviewer could not verify and why (the app was not run, Jira was unreachable, ...).

````

Number findings once across all three groups, so the developer can say "fix 2 and 5". Skip an
empty group. The `rule:` part names the file and heading the finding rests on; leave it out when
the finding is a plain bug.

Nothing found: `What this change does`, then `Ready for review.`, the lenses that ran, and
`Not checked`.

## 6. Ask what to do next

End the report with this one question, and nothing after it:

> Should I fix it or post the review to GitHub?

Use your agent's question tool when it has one, with the options **Fix** and **Post to GitHub**.
Leave out **Fix** when the report has no Must fix or Should fix, and leave out **Post to GitHub**
when the change has no PR. With neither left, end on the verdict instead.

### Fix

When the tree was already dirty, save a patch of that pre-fix state outside the checkout,
including untracked files, and keep it for an optional re-review. When the tree was clean, do not
copy file contents. The fixer does not commit, so `git diff` plus untracked files is the fix diff.

Start a **fresh** fixer agent: a new subagent or child session that has not seen this one, on the
strong tier (it writes code), in the review's working directory. Its brief stands on its own:

```text
You are on branch <branch> in the Finobo monorepo, in <working directory>. A review found the
issues below. Fix the "Fix" items in order. Keep each fix as small as the finding asks; do not
refactor around it.

## Fix
1. <title> — <path:line>
   Problem: <the concrete case>
   Fix: <the change>
   Rule: <AGENTS.md path and heading, when there is one>
2. ...

## Verify
- <each "Not checked" item, phrased as a thing to run or try, with the expected result>
- <a test to add for each fixed bug, when the finding asked for one>

## Leave alone
- <Nice to have findings, one line each. Fix one only if it is in a line you are already changing.>

When done, run the checks for the areas you touched:
<only the ones that apply, taken from the "Commands" section of the root AGENTS.md>
Then report what you fixed, what you could not fix and why, and stop. Do not commit or push.
```

Wait for the fixer's report. Summarize what it fixed, what remains, and the checks it ran. End
after reporting the fix unless the developer expressly requests a re-review.

A review of a PR, another branch or a commit range runs in a detached worktree, so the fixes land
there and not on the developer's branch. Keep that worktree, do not remove it while it holds
fixes, and give the developer its path.

### Re-review

Run only on explicit request. When the tree was dirty, diff the fixes against the pre-fix patch.
When it was clean, use `git diff` plus untracked files. Include files the fixes added or deleted.
Start one reviewer on the highest model tier of the lenses that raised the findings. Use the step
3 brief with the fix diff and those lenses. Pass the original findings as claims to check as
resolved. That list is the one exception to the no-opinion rule in step 3. The reviewer reads
connected code, as the contract requires, and reports any new problem the fix introduced. Verify
the findings using step 4, report the result, and ask the step 6 question once. Do not start
another round.

### Post to GitHub

Post the report as one review comment on the PR, from a file so the markdown survives:

```bash
gh pr review <n> --comment --body-file <report file in your scratch directory>
```

Never approve or request changes: that verdict is the human reviewer's. Give the developer the
link to the posted review.
