#!/usr/bin/env bash
# Checks branch-name.sh, and that its type list is still config-conventional's: .github/scripts/branch-name.test.sh
set -euo pipefail

script=$(cd "$(dirname "$0")" && pwd)/branch-name.sh

failures=0
expect() { # expect <branch> <keyed|keyless|invalid>
  local got
  got=$("$script" "$1") || got=invalid
  if [ "$got" = "$2" ]; then echo "ok   $1"; else echo "FAIL $1: wanted $2, got $got"; failures=$((failures + 1)); fi
}

expect feat/PLAT-42-oauth-pkce keyed
expect chore/MARKETING-15-marketing-branch-guard keyed
expect integration/PLAT-1100-onboarding-v2 keyed
expect docs/pr-draft-workflow keyless
expect feat/PLAT-42 invalid
expect feat/PLAT-42-oauthPkce invalid
expect feat/PLAT-42-oauth_pkce invalid
expect feature/PLAT-42-oauth invalid
expect PLAT-42-oauth invalid
expect integration/MARKETING-3-site invalid
expect cursor/plat-313-onboarding-api invalid

types=$(sed -n "s/^types='\(.*\)'$/\1/p" "$script")
conventional=$(node -e "import('@commitlint/config-conventional').then((m) => console.log(m.default.rules['type-enum'][2].sort().join('|')))")
if [ "$types" = "$conventional" ]; then echo "ok   types match config-conventional"; else
  echo "FAIL types: branch-name.sh has $types, config-conventional $conventional"; failures=$((failures + 1)); fi

[ "$failures" -eq 0 ]
