#!/usr/bin/env bash
# Feeds sample Bash tool calls to the PreToolUse guards (the Stop hook needs the real workspace):
# .claude/hooks/hooks.test.sh
set -euo pipefail

hooks=$(cd "$(dirname "$0")" && pwd)
repo=$(mktemp -d)
trap 'rm -rf "$repo"' EXIT
git -C "$repo" init -q
mkdir -p "$repo/apps/api/tests"

failures=0
expect() { # expect <allow|ask|deny> <hook> <cwd> <command>
  local json got
  json=$(node -e 'console.log(JSON.stringify({ hook_event_name: "PreToolUse", cwd: process.argv[1], tool_input: { command: process.argv[2] } }))' "$3" "$4")
  case $2 in
    *.mjs) got=$(cd "$3" && node "$hooks/$2" <<<"$json") ;;
    *) got=$(cd "$3" && bash "$hooks/$2" <<<"$json") ;;
  esac
  [[ $got =~ \"permissionDecision\":\"([a-z]+)\" ]] && got=${BASH_REMATCH[1]} || got=allow
  if [ "$got" = "$1" ]; then echo "ok   $1 $4"; else echo "FAIL $4: wanted $1, got $got"; failures=$((failures + 1)); fi
}

# Draft PRs and the preview label
expect allow command-guard.mjs "$repo" 'gh pr create --draft --title "feat(web): a" --body "b"'
expect allow command-guard.mjs "$repo" 'GH_TOKEN=x gh pr create -d --base staging --fill'
expect ask command-guard.mjs "$repo" 'GH_TOKEN=x gh pr ready 1'
expect deny command-guard.mjs "$repo" 'gh pr create --title "feat(web): a" --body "b"'
expect deny command-guard.mjs "$repo" 'git push -u origin HEAD && gh pr create --title t --body "mention --draft; | here"'
expect ask command-guard.mjs "$repo" 'gh pr ready 123'
expect deny command-guard.mjs "$repo" 'gh pr ready 1 && dotnet test'
expect allow command-guard.mjs "$repo" 'gh pr ready 123 --undo'
expect ask command-guard.mjs "$repo" 'gh pr edit 123 --add-label preview'
expect ask command-guard.mjs "$repo" 'gh pr create --draft --label bug,preview'
expect ask command-guard.mjs "$repo" 'gh pr create -d -l "preview"'
expect ask command-guard.mjs "$repo" 'gh issue edit 123 --add-label=preview'
expect allow command-guard.mjs "$repo" 'gh pr edit 123 --add-label bug --body "needs the preview label"'
expect allow command-guard.mjs "$repo" 'grep -rn "gh pr ready" .agents'

# dotnet from apps/api
expect deny command-guard.mjs "$repo" 'dotnet test apps/api/FinoboPlatform.slnx'
expect deny command-guard.mjs "$repo" 'dotnet format --verify-no-changes'
expect allow command-guard.mjs "$repo" 'cd apps/api && dotnet test FinoboPlatform.slnx'
expect allow command-guard.mjs "$repo" "cd \"$repo/apps/api\"; dotnet build FinoboPlatform.slnx"
expect allow command-guard.mjs "$repo/apps/api/tests" 'dotnet test'
expect deny command-guard.mjs "$repo/apps/api" 'cd .. && dotnet run --project api'
expect allow command-guard.mjs "$repo" 'dotnet --info && dotnet restore'
expect deny command-guard.mjs "$repo" '(cd apps/api && dotnet --info); dotnet build'
expect allow command-guard.mjs "$repo" '(cd apps/api && dotnet build)'

# A heredoc's body is data, not commands
expect allow command-guard.mjs "$repo" "git commit -F - <<'EOF'
fix(api): a

dotnet test now passes
gh pr ready 1
EOF"
expect deny command-guard.mjs "$repo" "cat <<-EOF >/dev/null
	dotnet test
	EOF
dotnet test"
expect allow command-guard.mjs "$repo" 'grep -c x <<<"dotnet test"'

# Branch-name format and the Jira key (jira-branch-guard.sh; the format itself is in branch-name.test.sh)
expect allow jira-branch-guard.sh "$repo" 'git checkout -b feat/PLAT-1-oauth-pkce'
expect allow jira-branch-guard.sh "$repo" 'git worktree add ../x -b integration/PLAT-9-onboarding'
expect deny jira-branch-guard.sh "$repo" 'git checkout -b feat/PLAT-1'
expect deny jira-branch-guard.sh "$repo" 'git switch -c feature/PLAT-1-oauth'
expect deny jira-branch-guard.sh "$repo" 'git checkout -b feat/PLAT-1-ok && git branch fix_PLAT-2'
expect deny jira-branch-guard.sh "$repo" 'git checkout -b docs/notes'
mkdir -p "$repo/docs" && touch "$repo/docs/notes.md"
expect allow jira-branch-guard.sh "$repo" 'git checkout -b docs/notes'
touch "$repo/apps/api/Program.cs"
expect deny jira-branch-guard.sh "$repo" 'git checkout -b docs/notes'

[ "$failures" -eq 0 ]
