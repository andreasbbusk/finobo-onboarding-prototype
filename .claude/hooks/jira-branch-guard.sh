#!/usr/bin/env bash
# Jira branch guard — blocks creation of a git branch whose name lacks a
# PLAT-<number> or MARKETING-<number> Jira issue key, so every branch (and
# therefore every unit of work) is tracked in Jira, or that breaks the git
# skill's §8 format (.github/scripts/branch-name.sh, which CI runs too).
#
# Exemption: if every file currently changed in the working tree (staged,
# unstaged, or untracked) is a doc/skill/meta-tooling file — .agents/,
# .claude/, .cursor/, docs/, AGENTS.md (any depth), .github/*.md,
# .github/rulesets/ (ruleset recreation payloads), skills-lock.json — the
# branch is allowed through without a Jira key. Any branch that touches even
# one file outside that allowlist still needs a key. This only fires when the
# working tree already has changes at branch-creation time (the normal flow:
# edit first, branch right before commit) — an empty working tree can't be
# classified, so it falls through to requiring a key.
#
# Wired as a PreToolUse(Bash) hook in .claude/settings.json. Reads the tool-call
# JSON on stdin, inspects the command, and emits a deny decision when a new
# branch would be created without a Jira key. Exits 0 (allow) for everything
# else, including branch listing, deletion, and rename.
#
# Also wired as a PostToolUse(Bash) hook: once a keyed branch exists, it tells
# Claude to move that issue to In Progress, a step that was often forgotten.
#
# No external dependencies (no jq): the command field is extracted with sed and
# the deny payload is built with pure-bash string escaping, so the hook runs in
# any bash (WSL, Git Bash, CI) without extra tooling installed.
set -euo pipefail

input=$(cat)

# Pull tool_input.command out of the stdin JSON. `[^"]*` stops at the command
# string's closing quote, so trailing fields (e.g. "description") are not
# swallowed. Missing field → empty string.
cmd=$(printf '%s' "$input" | sed -n 's/.*"command"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p')

# Detect branch-CREATION commands and capture each NEW BRANCH NAME. Match `git`
# only at a command boundary (start of string, after ; & | ( or an escaped
# newline) so a `grep`/`rg` whose *argument* mentions "git checkout -b" is not
# mistaken for a branch creation. `git -C <dir>` is accepted in front of:
#   git checkout -b|-B <name>
#   git switch  -c|-C <name>
#   git branch        <name>     (bare create; not list/-d/-m/--flags — the
#                                 name must not start with `-`)
#   git worktree add [<opts|path>…] -b|-B <name>
name_group=5
create_re='(^|[;&|(]|\\n)[[:space:]]*git([[:space:]]+-C[[:space:]]+[^;&|[:space:]]+)*[[:space:]]+(checkout[[:space:]]+-[a-zA-Z]*[bB]|switch[[:space:]]+-[a-zA-Z]*[cC]|branch|worktree[[:space:]]+add([[:space:]]+[^;&|[:space:]]+)*[[:space:]]+-[bB])[[:space:]]+([^-[:space:]][^;&|[:space:]]*)'

# Not a branch creation → allow (this also lets innocent grep/rg searches pass).
matches=$(printf '%s' "$cmd" | grep -oE "$create_re" || true)
if [[ -z "$matches" ]]; then
  exit 0
fi

branches=$(printf '%s\n' "$matches" | sed -nE "s/^${create_re}\$/\\${name_group}/p")

event=$(printf '%s' "$input" | sed -n 's/.*"hook_event_name"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p')
if [[ "$event" == "PostToolUse" ]]; then
  # The regex also matches a git command quoted inside another command, so only
  # branches that now exist count.
  keys=$(while IFS= read -r branch; do
    git rev-parse --verify --quiet "refs/heads/$branch" >/dev/null && printf '%s\n' "$branch"
  done <<<"$branches" | grep -oE '(PLAT|MARKETING)-[0-9]+' | sort -u | paste -sd ' ' - || true)
  if [[ -n "$keys" ]]; then
    printf '{"hookSpecificOutput":{"hookEventName":"PostToolUse","additionalContext":"%s"}}\n' \
      "A branch for Jira issue ${keys} was just created. Its status should be In Progress now (jira skill, Issue - branch - PR). If it is still To Do, transition it with transitionJiraIssue and transitionId 21 (In Progress), which runs without a prompt once that branch is checked out."
  fi
  exit 0
fi

deny() {
  # JSON-escape the reason (backslash, double-quote, newline) with pure bash.
  local escaped=$1
  escaped=${escaped//\\/\\\\}
  escaped=${escaped//\"/\\\"}
  escaped=${escaped//$'\n'/\\n}
  printf '{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"deny","permissionDecisionReason":"%s"}}\n' "$escaped"
  exit 0
}

# Every created branch is checked BY NAME — not by the whole command, so a key in
# a comment or in a second, chained branch cannot wave a keyless one through.
keyless=0
bad=''
while IFS= read -r branch; do
  if ! kind=$(bash "$(dirname "${BASH_SOURCE[0]}")/../../.github/scripts/branch-name.sh" "$branch"); then
    bad+=" $branch"
  elif [[ "$kind" == keyless ]]; then
    keyless=1
  fi
done <<<"$branches"

if [[ -n "$bad" ]]; then
  deny "Branch name${bad} does not follow the git skill's §8 format. Use one of:

  <type>/<PLAT|MARKETING>-<n>-<kebab-summary>   e.g. feat/PLAT-42-oauth-pkce
  integration/PLAT-<n>-<kebab-summary>          a stacked-PR integration branch
  <type>/<kebab-summary>                        only when every changed file is doc/skill-only

<type> is a Conventional Commits type from the git skill §2, and the summary is lowercase kebab-case. If no Jira issue fits yet, search Jira before creating one (jira skill)."
fi

if [[ "$keyless" -eq 0 ]]; then
  exit 0
fi

# --- Doc/skill exemption ------------------------------------------------
# Every path touching only meta-tooling/prose is exempt from the Jira-key
# requirement. Only applies when there ARE changes to classify; an empty
# working tree falls through to the deny path below.
docs_only_re='(^|/)(\.agents|\.claude|\.cursor|docs)/|(^|/)AGENTS\.md$|^\.github/.*\.md$|^\.github/rulesets/|^skills-lock\.json$'

changed=$(git status --porcelain=v1 --untracked-files=all 2>/dev/null | cut -c4-)

if [[ -n "$changed" ]]; then
  all_docs=1
  while IFS= read -r path; do
    [[ -z "$path" ]] && continue
    # Rename lines read "old -> new" — classify by the new path.
    path=${path##*-> }
    if ! printf '%s' "$path" | grep -Eq "$docs_only_re"; then
      all_docs=0
      break
    fi
  done <<<"$changed"

  if [[ "$all_docs" -eq 1 ]]; then
    exit 0
  fi
fi

read -r -d '' reason <<'EOF' || true
Branch names must carry a PLAT-<number> or MARKETING-<number> Jira key so every piece of work is tracked in Jira.

Exception: if every changed file is doc/skill/meta-tooling only (.agents/, .claude/, .cursor/, docs/, AGENTS.md, .github/*.md, .github/rulesets/, skills-lock.json), no Jira key is required — but this branch's working-tree changes include at least one file outside that allowlist (or there were no changes yet to classify).

Before creating this branch — search Jira thoroughly first; do not create a new issue until reuse is ruled out (see the `jira` skill):

  1. Identify which epic, story, task, bug, or subtask this work belongs to.
  2. Run at least 2–3 searchJiraIssuesUsingJql queries:
     - keyword search (summary ~ / text ~) for the work's main terms
     - type-scoped search when you know the hierarchy level
     - parent walk (key = PLAT-N OR parent = PLAT-N; then subtasks of candidates)
  3. List what you found (PLAT-N, summary, status). Reuse an existing key if it fits.
  4. Create a new issue only after no match fits AND the user confirms parent + type.
     Use a short summary (≤ ~60 chars); see the `jira` skill Names & descriptions.
  5. Re-create the branch as <type>/PLAT-<n>-<kebab-summary> or <type>/MARKETING-<n>-<kebab-summary> (see the `git` skill).

If work later drifts out of this branch's scope, stop and repeat these steps for a fresh branch + issue.
EOF

deny "$reason"
