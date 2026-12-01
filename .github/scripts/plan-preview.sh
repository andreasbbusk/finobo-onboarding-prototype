#!/usr/bin/env bash
# What one push to a labelled pull request deploys to its preview (docs/build-infra.md#preview-deployments).
# Prints key=value lines for $GITHUB_OUTPUT. Needs the history of both commits below, and reads:
#   STAGING          staging's tip, which dev's API runs
#   HEAD             the pull request's head
#   API_SHA          the commit the preview's API was built from, empty when it has none
#   MIGRATED_SHA     the commit its own database was last migrated from, empty when it has none
#   API_EXISTS, WEB_EXISTS, DATABASE_EXISTS   true or false, as dev holds them now
set -euo pipefail

sql=apps/api/tools/FinoboPlatform.Migrator/Sql
# What the web image is built from (ci.yml's web-image filter), and the contract it calls.
web=(apps/web packages apps/api/openapi.json apps/api/pii-redaction.json bicep/web.bicep package.json pnpm-lock.yaml pnpm-workspace.yaml turbo.json .npmrc .dockerignore)

changed() {
  local from=$1
  shift
  [ -n "$(git diff --name-only "$from" "$HEAD" -- "$@")" ]
}
# Since the last deploy. A commit this clone lacks, force-pushed away or never deployed, counts as changed.
changed_since() {
  local from=$1
  shift
  ! git cat-file -e "$from^{commit}" 2> /dev/null || changed "$from" "$@"
}

# Against staging, not the pull request's base, because dev runs staging: a slice into an integration
# branch that changes the API needs its own, since dev's lacks the integration branch's changes too.
merge_base=$(git merge-base "$STAGING" "$HEAD")
own_api=false
own_web=true
own_database=false
if changed "$merge_base" apps/api; then
  own_api=true
  changed "$merge_base" "${web[@]}" || own_web=false
  # Against staging's tip, so a branch behind a staging migration gets a database of its own too.
  git diff --quiet "$STAGING" "$HEAD" -- "$sql" || own_database=true
fi

reset_database=false
if $own_database && [ "$DATABASE_EXISTS" = true ] && changed_since "$MIGRATED_SHA" "$sql"; then
  reset_database=true
fi
migrate=false
if $own_database && { [ "$DATABASE_EXISTS" != true ] || $reset_database; }; then
  migrate=true
fi
# Also when the API moves between its own database and dev's, which only a deploy changes.
deploy_api=false
if $own_api && { [ "$API_EXISTS" != true ] || $migrate || [ "$own_database" != "$DATABASE_EXISTS" ] ||
  changed_since "$API_SHA" apps/api bicep; }; then
  deploy_api=true
fi

# What an earlier push deployed and this one no longer has.
prune=()
if ! $own_api; then
  if [ "$API_EXISTS" = true ] || [ "$DATABASE_EXISTS" = true ]; then
    prune+=(api job database queue)
  fi
else
  if [ "$WEB_EXISTS" = true ] && ! $own_web; then
    prune+=(web)
  fi
  if [ "$DATABASE_EXISTS" = true ] && ! $own_database; then
    prune+=(job database)
  fi
fi

echo "own-api=$own_api"
echo "web=$own_web"
echo "own-database=$own_database"
echo "deploy-api=$deploy_api"
echo "migrate=$migrate"
echo "reset-database=$reset_database"
echo "prune=${prune[*]-}"
