#!/usr/bin/env bash
# The ordering check of release-staging.yml: is SHA still staging's tip? Merges' CI runs finish in any
# order, and a re-run keeps its commit, so a run that is not the tip would put an older commit over a
# newer one. Staging is never force-pushed, so the tip holds SHA, and its own release follows once its CI
# passes. Reads SHA and GH_TOKEN, and writes tip=true or tip=false to GITHUB_OUTPUT.
set -euo pipefail

tip=$(gh api "repos/$GITHUB_REPOSITORY/branches/staging" --jq .commit.sha)
if [ "$tip" = "$SHA" ]; then
  echo "$SHA is staging's tip"
  echo "tip=true" >> "$GITHUB_OUTPUT"
else
  echo "::notice::staging has moved on to $tip, which holds $SHA, so this run releases nothing more. $tip's release follows once its CI passes."
  echo "tip=false" >> "$GITHUB_OUTPUT"
fi
