#!/usr/bin/env bash
# Is a branch behind a breaking API change on its base? Fails when <base>'s apps/api/openapi.json
# breaks the spec the branch was built on: the one at <merge-base>, where it last met the base.
#   contracts-behind.sh <merge-base> <base>   (commits in the local history; needs `pnpm install`)
# No waiver: the contract-breaking-change label lets the PR that makes a break merge, not the
# branches behind it. Merging the base into the branch (Update branch) clears it.
set -euo pipefail

merge_base=$1
base=$2
spec=apps/api/openapi.json

# Fail closed: below, an unknown commit would read as "no spec" and pass.
git rev-parse --verify --quiet "$merge_base^{commit}" > /dev/null
git rev-parse --verify --quiet "$base^{commit}" > /dev/null

if git diff --quiet "$merge_base" "$base" -- "$spec"; then
  echo "$spec is unchanged since the merge base $merge_base"
  exit 0
fi

dir=$(mktemp -d)
# `{}` when the merge base predates the spec: every operation is then new, none broken.
git show "$merge_base:$spec" > "$dir/merge-base.json" 2> /dev/null || echo '{}' > "$dir/merge-base.json"
git show "$base:$spec" > "$dir/base.json"

echo "comparing $spec at the merge base $merge_base with the base $base"
if ! env -u CONTRACT_BREAK_WAIVED pnpm --filter @finobo/api-contracts exec tsx scripts/check-breaking-change.ts \
  "$dir/merge-base.json" "$dir/base.json"; then
  echo "::error::The base branch has a breaking API change this branch does not have. Update the branch from it to clear this; the contract-breaking-change label does not waive it."
  exit 1
fi
