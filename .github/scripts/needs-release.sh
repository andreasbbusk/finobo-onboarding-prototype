#!/usr/bin/env bash
# Does SHA change anything a running app can see, compared with the commit prod last released? A merge
# that touches only docs would otherwise spend about 22 minutes building, migrating, deploying and
# smoke-testing three environments that end up running the same thing. Prod is the reference, not the
# previous commit: a code change whose release failed is still waiting, so the next merge ships it.
# Any doubt releases. Reads SHA, EVENT (the ci run's event) and GH_TOKEN, and writes release=true or
# release=false to GITHUB_OUTPUT.
set -euo pipefail

release_and_exit() {
  echo "$1, so $SHA is released."
  echo "release=true" >> "$GITHUB_OUTPUT"
  exit 0
}

# Paths no image, template or workflow reads. Anything else, or a new path, releases.
docs_only() {
  case "$1" in
    docs/* | plans/* | .agents/* | .claude/* | .cursor/* | .codex/*) return 0 ;;
    */AGENTS.md | */README.md) return 0 ;;
    apps/* | packages/*) return 1 ;;
    *.md) return 0 ;;
    *) return 1 ;;
  esac
}

[ "$EVENT" != workflow_dispatch ] || release_and_exit "A ci run dispatched on staging forces a release"

repo="repos/$GITHUB_REPOSITORY"

# prod_sha is the newest commit prod deployed. Every job of a prod release records a deployment under it.
# If any of them did not succeed, or did not come from a release-staging run that finished green, release:
# this never falls back to an older green commit. A prod infra or rollback dispatch records deployments
# too, and a release still running may have prod jobs left to fail, so neither counts.
deployments=$(gh api "$repo/deployments?environment=prod&per_page=20" --jq '.[] | "\(.id) \(.sha)"') ||
  release_and_exit "Prod's deployments could not be read"
[ -n "$deployments" ] || release_and_exit "Prod has no deployment yet"
prod_sha=$(head -n 1 <<< "$deployments" | cut -d' ' -f2)
while read -r id sha; do
  [ "$sha" = "$prod_sha" ] || continue
  read -r state log_url < <(gh api "$repo/deployments/$id/statuses?per_page=1" --jq '.[0] | "\(.state) \(.log_url)"') ||
    release_and_exit "Prod deployment $id's status could not be read"
  [ "$state" = success ] || release_and_exit "Prod's release of $prod_sha is not complete (deployment $id is ${state:-without a status})"
  # log_url is …/actions/runs/<run id>/job/<job id>.
  run=${log_url#*/actions/runs/}
  run=${run%%/*}
  [[ "$run" =~ ^[0-9]+$ ]] || release_and_exit "Prod deployment $id names no workflow run"
  made_by=$(gh api "$repo/actions/runs/$run" --jq '"\(.path) \(.conclusion)"') ||
    release_and_exit "Run $run, which made prod deployment $id, could not be read"
  [ "$made_by" = ".github/workflows/release-staging.yml success" ] ||
    release_and_exit "Prod deployment $id of $prod_sha came from run $run ($made_by), not a finished, green release-staging run"
done <<< "$deployments"

# The compare API lists at most 300 files; a longer list could hide a code change. A moved file counts
# under its old path too, so moving one out of an app into docs/ releases.
files=$(gh api "$repo/compare/$prod_sha...$SHA" --jq 'if .status == "ahead" and (.files | length) < 300 then (.files[] | .filename, (.previous_filename // empty)) else "!" end') ||
  release_and_exit "$prod_sha and $SHA could not be compared"
[ "$files" != "!" ] || release_and_exit "$SHA is not simply ahead of $prod_sha, or changes too many files to list"
while read -r file; do
  [ -z "$file" ] || docs_only "$file" || release_and_exit "$file changed since $prod_sha, which prod runs"
done <<< "$files"

echo "::notice::Only docs changed since $prod_sha, which prod runs, so $SHA is not released. The next change that reaches an app releases both."
echo "release=false" >> "$GITHUB_OUTPUT"
