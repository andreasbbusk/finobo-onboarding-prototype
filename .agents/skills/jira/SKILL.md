---
name: jira
description: Read, search and write PLAT Jira issues through the Atlassian MCP server. Use when the user mentions Jira, a PLAT issue key, an epic, story, bug or sprint, or starts work tracked in Jira.
---

# Jira Workflow (Finobo Platform)

## When to use

- Apply the pre-finalize checklist before reporting any Jira task done.
- TRIGGER when: the user mentions Jira, a PLAT-<number> issue key, an epic, story, task, bug, or subtask, a sprint or backlog item; asks to read, search, create, update, comment on, or transition an issue; or starts work that should be tracked against a Jira issue.
- SKIP: git branch/commit/PR mechanics (use the `git` skill — it owns the PLAT-key branch prefix); questions answerable from the local repo with no Jira lookup.

This repo talks to Jira through the **Atlassian MCP server**, declared as `atlassian` →
`https://mcp.atlassian.com/v2/mcp` in each agent's MCP config. Claude Code, Codex and
Cursor all read this skill, and a client may show the tools under its own prefix, so
tools are named here by their bare operation name (`searchJiraIssuesUsingJql`). Read
this before any Jira call — it saves discovery round-trips and encodes the permission
and hierarchy rules specific to this site.

The old `https://mcp.atlassian.com/v1/sse` transport was sunset on 2026-06-30. v2 renamed
some Jira tools and parameters, so a v1 habit fails: `getVisibleJiraProjects` is now
`listJiraProjects`, `addCommentToJiraIssue` is `addOrEditJiraIssueComment`, and
`createJiraIssue` takes `issueType` and `assignee`, not `issueTypeName` and
`assignee_account_id`.

## Site constants (don't rediscover these)

- **Site:** `finobo-aps.atlassian.net`
- **cloudId:** `7f30f264-daba-41f6-a0f6-a8f74c312e3e` — pass as `cloudId` to every tool.
- **Project key:** `PLAT` (name: _Finobo Platform_, project id `10000`). Team-managed
  (next-gen) project.

Only call `getAccessibleAtlassianResources` / `listJiraProjects` if a tool rejects the
constants above (e.g. the cloudId changed) — otherwise skip straight to the issue tools.

## How v2 exposes tools

The server puts a small set of **primary** tools in the client's tool list. For Jira they
are `searchJiraIssuesUsingJql`, `getJiraIssue`, `createJiraIssue`, `editJiraIssue`,
`transitionJiraIssue` and `addOrEditJiraIssueComment`, plus `atlassianUserInfo` and
`getAccessibleAtlassianResources`. If one is missing from your list, reach it through
`execute`. Everything else is in a catalog reached through two meta-tools:

- **`discover`** — describe the goal in plain language; it returns the operation's exact
  `name` and `inputs`. Don't use it for a tool you already have as a primary tool.
- **An execute-family tool** — runs a catalog operation by name. Your client exposes
  either one `execute` or `executeRead` / `executeWrite` / `executeDestructive`; use the
  tier that matches the operation.

```
executeRead(   # or execute(...)
  name="listJiraProjectIssueTypesMetadata",
  cloudId="7f30f264-daba-41f6-a0f6-a8f74c312e3e",
  inputs={"projectIdOrKey": "PLAT"}
)
```

- `cloudId` is top-level, beside `name` and `inputs` — never inside `inputs`.
- `inputs` is a flat object.
- **Use the exact parameter names from the live schema.** The server drops an unknown
  parameter without an error, so a misspelled one succeeds and is silently ignored.
- Catalog operations this skill uses: `listJiraProjects`,
  `listJiraProjectIssueTypesMetadata`, `getJiraIssueTypeMetaWithFields`,
  `listJiraIssueTransitions`, `lookupJiraAccountId` and `listJiraIssueComments` (reads),
  and `createJiraIssueLink` (a write). For anything else, find the operation with
  `discover` rather than guessing a name.

## Permissions

- **Reads run freely**: `getJiraIssue`, `searchJiraIssuesUsingJql`, `atlassianUserInfo`,
  `discover`, and catalog reads through `executeRead`.
- **Writes ask first**: `createJiraIssue`, `editJiraIssue`, `transitionJiraIssue`,
  `addOrEditJiraIssueComment`, and catalog writes through `executeWrite`. One exception:
  `.claude/hooks/jira-in-progress-approval.mjs` approves moving an issue whose branch
  is checked out in any worktree of the repo to In Progress (`transitionId` `21`)
  without a prompt.
- **Destructive calls never run**: `executeDestructive` is denied, and the delete
  operations are off server-side (`delete_jira`). If removal is wanted, surface it to the user.

A client with a single `execute` hides the tier, so judge each call by its operation:
reads run, writes ask, deletes never.

## Issue hierarchy

Decided 13 Oct 2026. PLAT is team-managed. Work types are **Epic, Story, Task,
Bug, and Subtask**. Feature and Issue are deleted: leave them out of type lists
and JQL, because a query that names a deleted type can fail. Parentage is the
single `parent` field at every level.

```
Epic                         milestone, closable    e.g. PLAT-594 "M1 Foundation"
 └─ Story / Task             parent = the Epic
     └─ Subtask              parent = the Story or Task
Bug                          near-term fix, no epic parent
                             (blocks a milestone → parent = that epic)
```

- `issueType` values: `Epic`, `Story`, `Task`, `Bug`, `Subtask`.
- Milestone epics: PLAT-594 M1 Foundation through PLAT-598 M5 Cutover/launch.
  An epic is a milestone. It closes when the milestone is done. There is no
  catch-all epic ("Known bugs", "Enhancements"). Unplanned work is a backlog
  Story. Open a bug epic only for an actual bug hunt.
- To create a Story under a milestone epic: `issueType: "Story"`, `parent: "PLAT-594"`.
- To create a Task under a milestone epic: `issueType: "Task"`, `parent: "PLAT-594"`.
- To create a Subtask under a Story or Task: `issueType: "Subtask"`,
  `parent: "PLAT-<story-or-task>"`.
- A Subtask's `parent` is its Story or Task, **not** the Epic. Walk two levels to
  get from a subtask to its epic.
- A Bug is a near-term fix and has no epic parent. When the bug blocks a
  milestone, set `parent` to that milestone epic.
- PLAT covers all platform work. Views filter by epic or label.

## Statuses

`To Do` → `In Progress` → `Pending Review` → `Approved – ready to merge` → `Done`,
plus `Changes Requested` for a declined PR (resume work from `In Progress`). Status
is a workflow transition, not an editable field: list the valid moves with
`listJiraIssueTransitions` (through `executeRead`), then apply one with
`transitionJiraIssue`. These transitions normally fire automatically from GitHub
events (branch, PR open, PR approved, PR merged, PR declined) — see the Confluence
"Dev Workflow & Conventions (PLAT)" page.

## Reading & searching

- **Always pass a narrow `fields` list** and a `maxResults`. Good default:
  `["summary","status","issuetype","priority","parent","assignee"]`. Page on with
  `nextPageToken`.
- Search returns a compact view. Custom fields (sprint, story points) are omitted
  unless you pass `view: "full"` or name the `customfield_*` IDs, and they come back
  under `fields.customFields`.
- `getJiraIssue` reports how many comments an issue has, not their bodies. Read them
  with `listJiraIssueComments`.
- `search` is Rovo semantic search over natural language. JQL goes to
  `searchJiraIssuesUsingJql`, never to `search`.
- If a result still overflows and your client saves it to a file, **don't read it
  whole** — probe with `jq 'type, length, keys?'` then extract slices, or hand it to a
  subagent.
- Useful JQL:
  - One issue + its children: `key = PLAT-594 OR parent = PLAT-594`
  - Subtasks of several Story or Task parents: `parent in (PLAT-5, PLAT-14)`
  - My open work: `assignee = currentUser() AND statusCategory != Done`
  - Order with `ORDER BY created ASC` (or `rank`) for stable hierarchy output.
  - Keyword search (open + recent): `project = PLAT AND statusCategory != Done AND (summary ~ "oauth" OR text ~ "oauth") ORDER BY updated DESC`
  - Type-scoped scan: `project = PLAT AND issuetype in (Epic, Story, Task, Bug, Subtask) AND summary ~ "branch guard" ORDER BY updated DESC`

## Search before create (mandatory)

**Never call `createJiraIssue` until you have searched.** Prefer reusing an existing
issue (comment, transition, edit) over creating a duplicate. Jira noise from
near-duplicate epics, stories, tasks, bugs, and subtasks is the main failure mode.

### Minimum search pass

Run **at least 2–3** `searchJiraIssuesUsingJql` calls with the narrow `fields` list
from Reading & searching. Do not skip this because the user asked you to "create an
issue" — search first, then create only if nothing fits.

1. **Keyword search** — `summary ~` and/or `text ~` for the work's main nouns/verbs
   (feature name, module, error, endpoint). Include open issues and recently updated
   done items when the work might extend something already shipped.
2. **Type-scoped scan** — when you know the hierarchy level, filter
   `issuetype in (Epic, Story, Task, Bug, Subtask)` and search summaries.
3. **Parent walk** — when a likely epic, Story, or Task is known:
   - `key = PLAT-N OR parent = PLAT-N`
   - then subtasks: `parent in (PLAT-a, PLAT-b, …)` for candidate Story or Task parents

Vary JQL if the first pass returns nothing useful (synonyms, shorter keywords, parent
epic only). Spending time here is cheaper than filing a duplicate.

### Report before proposing create

Before calling `createJiraIssue`, show the user what you found:

- Each candidate: `PLAT-N` — summary — status — issuetype
- Which one you recommend reusing (if any), or why none fit
- If two or more could match, **ask** — do not pick arbitrarily or create a sibling

Only after that: restate `parent`, `issueType`, and the proposed **short** summary;
get confirmation (existing write-ask rule), then create.

## Writing (asks before each write)

- **Search before create** (see above). Creating without a documented search pass is
  a checklist failure.
- **Confirm parent + type before creating.** Creating an issue under the wrong
  parent or as the wrong type is the most common mistake — restate `parent` and
  `issueType` in your pre-call message.
- Create parent-before-child: make the Story or Task under its milestone epic,
  capture its returned key, then fan out the Subtasks with that key as `parent`.
  Independent subtasks can be created in parallel.
- **Assign to the current user by default.** Every issue you create gets the
  developer running the session as Assignee unless the user names someone else or
  explicitly says leave it unassigned. Pass the accountId as `assignee`. Resolve the
  current user's accountId once via `atlassianUserInfo`, or a named person's with
  `lookupJiraAccountId` (`inputs={"query": "<name or email>"}`), and reuse it for the
  session.
- Write descriptions in Markdown.
- **Names & descriptions** — keep both short and plain. If the `humanizer` skill is
  available, run it on the draft summary and description before create.
  - **Summary:** concrete, ≤ ~60 characters when possible. Verb + object
    (`Add OAuth PKCE flow`, `Fix branch guard false positive`). No significance
    padding, no "Implement comprehensive…", no marketing tone.
  - **Description:** 2–5 bullets or 1–3 short sentences: what, why (if not obvious),
    done-when. No preamble ("This issue aims to…"), no rule-of-three filler, no AI
    vocabulary (`leverage`, `comprehensive`, `robust`, `seamless`, `enhance`,
    `landscape`, `pivotal`, `underscore`), no em dashes.
  - **Before → after (summary + description):**

    Before:
    > Summary: Implement comprehensive OAuth PKCE enhancement for seamless auth
    > Description: This feature will leverage the existing auth infrastructure to
    > deliver a robust, end-to-end PKCE flow, ensuring enhanced security across
    > the platform landscape. Key objectives include token exchange, callback
    > handling, and comprehensive error handling.

    After:
    > Summary: Add OAuth PKCE flow
    > Description:
    > - Authorization code + PKCE on login and callback routes
    > - Done when e2e login passes with PKCE enabled
  - Priority has its own `priority` parameter. Set other fields (labels, custom
    fields) via `additional_fields`, e.g. `{"labels": ["mcp"]}`. Team-managed
    PLAT has no Components field, so do not pass `components`. An Area dropdown
    is proposed and does not exist yet; do not set it.
- If a create fails on a required field, read the type's fields with
  `getJiraIssueTypeMetaWithFields` (`inputs={"projectIdOrKey": "PLAT", "issueTypeId": "<id>"}`,
  the id from `listJiraProjectIssueTypesMetadata`), ask the user for the values, and retry.
- Edit fields with `editJiraIssue`; only fields editable on that issue can be set.
- Comment with `addOrEditJiraIssueComment` (`issueIdOrKey`, `commentBody`).
- **Never delete an issue** (see [Permissions](#permissions) and
  [Superseding instead of deleting](#superseding-instead-of-deleting)).

## Conventions

- Write every summary, description, and comment in **English**. Keep the tone
  neutral. Leave out confidential details, including seniority and who is given
  learning work.
- When the view or component has a Paper design, put the Paper URL in the
  description.
- API contracts are generated from the backend. When the frontend needs a
  contract before that endpoint exists, build the stub in `apps/api`.
- Team-managed PLAT has no Components field. An Area dropdown is proposed and
  does not exist yet. Do not set it.

## Superseding instead of deleting

When an issue is replaced, keep it and mark it superseded. Do not delete it.

1. Prefix the summary with `SUPERSEDED:`.
2. Add a **relates to** link (`createJiraIssueLink`) to the replacing issue or epic.
3. Comment with what replaces it.
4. Transition the issue to **Done**. There is no Won't Do status.

## Bulk changes

The API cannot change an issue's type. Retype and reparent are separate bulk
operations in the Jira UI, in this order:

1. Change the type.
2. Rerun the same JQL so the result set is the retyped issues.
3. Set the parent.

## Issue ↔ branch ↔ PR

The `git` skill owns branch/commit/PR mechanics; this skill supplies the key and
the Jira-side lifecycle.

- Branch names carry the key: `<type>/PLAT-<number>-<kebab>` (enforced by the
  `git` skill's branch guard). Reference the issue in commits/PRs with
  `Refs PLAT-<n>` / `Closes PLAT-<n>`. A doc/skill-only branch needs no issue
  (`git` skill §8).
- **Milestone epic or parent Story** → the integration branch (or the bottom layer of a
  native stack) — see the `stacked-pull-requests` skill.
- **Story, Task, or Subtask** → one slice each, with its own branch and PR. A
  Subtask is the slice only when its parent is a Story or Task.
- Lifecycle: **In Progress** when you branch (in Claude Code the branch guard's
  `PostToolUse` hook prompts this move, and it runs without asking once the branch
  is checked out). The Grok bot moves the issue after that.

## Pre-finalize checklist

Before reporting a Jira task done:

- [ ] Used the hardcoded `cloudId` + `PLAT` key (no needless discovery calls).
- [ ] Reads used a narrow `fields` list and a `maxResults`; no whole-file reads of spilled results.
- [ ] Catalog operations went through `execute` with `cloudId` top-level and parameter names taken from the live schema.
- [ ] For any create: ran the minimum search pass (2–3 JQL queries); reported candidates to the user.
- [ ] For any create: no suitable existing issue, or user confirmed reuse is not possible.
- [ ] For any create: summary and description are short and plain (humanizer applied if available).
- [ ] For any create: `parent` and `issueType` were stated and correct for the hierarchy.
- [ ] For any create: `issueType` is Epic, Story, Task, Bug, or Subtask.
- [ ] For any create: an Epic is a milestone (PLAT-594 M1 Foundation through PLAT-598 M5 Cutover/launch, or a later milestone epic), and it is closable. No catch-all epic.
- [ ] For any create: a Bug has no epic parent unless it blocks that milestone.
- [ ] For any create: summary and description are English and neutral, with no confidential details.
- [ ] For any create: when the view or component has a Paper design, the description includes the Paper URL.
- [ ] For any create: Assignee set to the current user, unless the user specified otherwise.
- [ ] Every write was confirmed first. No delete attempted, no `executeDestructive` call.
- [ ] Reported the resulting issue key(s) and `browse/` URL(s) back to the user.
