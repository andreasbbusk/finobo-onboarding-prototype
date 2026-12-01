#!/usr/bin/env bash
# Stop hook: when Claude ends a turn with uncommitted .ts/.tsx/.mjs changes, lint and
# typecheck the packages they touch and the packages that depend on them. Turbo's [HEAD]
# filter counts staged, unstaged and untracked files. A failure goes to stderr with exit 2,
# which hands it back to Claude; nothing to check, or all green, exits 0 without output.
#
# Wired as a Stop hook in .claude/settings.json.
set -uo pipefail

input=$(cat)

# Claude is already continuing because of this hook: let the turn end rather than loop on an
# error it cannot fix.
grep -Eq '"stop_hook_active"[[:space:]]*:[[:space:]]*true' <<<"$input" && exit 0

git status --porcelain=v1 --untracked-files=all 2>/dev/null | grep -Eq '\.(ts|tsx|mjs)"?$' || exit 0

turbo="$(git rev-parse --show-toplevel)/node_modules/.bin/turbo"
[[ -x "$turbo" ]] || exit 0

if ! out=$("$turbo" run lint typecheck --filter='...[HEAD]' --output-logs=errors-only 2>&1); then
  # The tree may hold the user's or another agent's uncommitted work, not only this turn's.
  printf "Lint or typecheck fails in a package with uncommitted changes, or in one depending on it. If this turn's changes caused it, fix it; otherwise tell the user what fails and stop (last 150 lines):\n\n%s\n" \
    "$(tail -n 150 <<<"$out")" >&2
  exit 2
fi
