#!/usr/bin/env bash
# Checks plan-preview.sh against a throwaway repository: .github/scripts/plan-preview.test.sh
set -euo pipefail

plan=$(cd "$(dirname "$0")" && pwd)/plan-preview.sh
repo=$(mktemp -d)
trap 'rm -rf "$repo"' EXIT
cd "$repo"
git init -q -b staging
git config user.email test@example.com
git config user.name test

sql=apps/api/tools/FinoboPlatform.Migrator/Sql
commit() { # commit <file>...: touch each file with new content and commit
  for file in "$@"; do
    mkdir -p "$(dirname "$file")"
    echo "$RANDOM" >> "$file"
  done
  git add -A
  git commit -qm "$*"
  git rev-parse HEAD
}
branch() { git checkout -q -b "$1" "$2"; }

base=$(commit apps/api/Program.cs "$sql/001.sql" apps/web/index.ts packages/api-contracts/index.ts bicep/api.bicep)

failures=0
# expect <name> <expected lines...>, with the state in the environment.
expect() {
  local name=$1 got
  shift
  got=$("$plan")
  for line in "$@"; do
    if ! grep -qx "$line" <<< "$got"; then
      echo "FAIL $name: wanted $line, got:"
      echo "$got"
      failures=$((failures + 1))
      return
    fi
  done
  echo "ok   $name"
}
fresh() { export API_SHA='' MIGRATED_SHA='' API_EXISTS=false WEB_EXISTS=false DATABASE_EXISTS=false; }
export STAGING=$base

branch web "$base"
fresh
HEAD=$(commit apps/web/index.ts) expect "web-only" own-api=false web=true deploy-api=false migrate=false prune=

API_EXISTS=true DATABASE_EXISTS=true HEAD=$(git rev-parse HEAD) \
  expect "web-only after an API" own-api=false web=true deploy-api=false "prune=api job database queue"

branch api "$base"
fresh
export HEAD
HEAD=$(commit apps/api/Program.cs)
expect "API-only, first push" own-api=true web=false own-database=false deploy-api=true migrate=false prune=

API_SHA=$HEAD API_EXISTS=true WEB_EXISTS=true \
  expect "API unchanged since its deploy, web left over" deploy-api=false prune=web

API_SHA=$base API_EXISTS=true expect "API changed since its deploy" deploy-api=true

API_SHA=0000000000000000000000000000000000000000 API_EXISTS=true \
  expect "API's commit force-pushed away" deploy-api=true

HEAD=$(commit packages/api-contracts/index.ts)
expect "contract change" own-api=true web=true

branch lockfile "$base"
fresh
commit apps/api/Program.cs > /dev/null
HEAD=$(commit pnpm-lock.yaml)
expect "API and lockfile change" own-api=true web=true

branch schema "$base"
fresh
HEAD=$(commit "$sql/002.sql")
expect "schema change, first push" own-api=true own-database=true migrate=true reset-database=false deploy-api=true

API_SHA=$HEAD MIGRATED_SHA=$HEAD API_EXISTS=true DATABASE_EXISTS=true \
  expect "schema unchanged since its migration" migrate=false reset-database=false deploy-api=false prune=

migrated=$HEAD
HEAD=$(commit "$sql/003.sql")
API_SHA=$migrated MIGRATED_SHA=$migrated API_EXISTS=true DATABASE_EXISTS=true \
  expect "schema changed since its migration" migrate=true reset-database=true deploy-api=true

# preview-deploy.yml empties MIGRATED_SHA when the last execution failed.
API_SHA=$HEAD API_EXISTS=true DATABASE_EXISTS=true \
  expect "migration never succeeded" migrate=true reset-database=true deploy-api=true

API_SHA=$HEAD MIGRATED_SHA=0000000000000000000000000000000000000000 API_EXISTS=true DATABASE_EXISTS=true \
  expect "migrated commit force-pushed away" migrate=true reset-database=true

git rm -q "$sql/002.sql" "$sql/003.sql"
HEAD=$(commit apps/api/Program.cs)
API_SHA=$migrated MIGRATED_SHA=$migrated API_EXISTS=true DATABASE_EXISTS=true \
  expect "schema back in line with staging" own-api=true own-database=false deploy-api=true migrate=false "prune=job database"

git checkout -q staging
STAGING=$(commit "$sql/004.sql")
branch behind "$base"
fresh
HEAD=$(commit apps/api/Program.cs)
expect "behind a staging migration" own-api=true own-database=true migrate=true

[ "$failures" = 0 ] || exit 1
