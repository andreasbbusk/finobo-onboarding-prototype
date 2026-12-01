#!/usr/bin/env bash
# Writes the redirect URIs of dev's staff registration, platform-staff-access-dev, from GitHub's state:
# dev's admin app, the local one, and the admin app callback of every open pull request with the preview
# label, which is what that preview's API names. Every run writes the whole list and reads nothing back
# from Entra, so a run that was cancelled, or read a stale list, is mended by the next.
# Reads GITHUB_REPOSITORY, and runs as whoever az and gh are signed in as: id-dev-platform-redirects in
# preview-callbacks.yml (docs/setup/entra-tenant-setup.md#preview-callbacks-on-devs-staff-registration).
set -euo pipefail

# Dev's Container Apps environment's default domain, which changes only if that environment is recreated. Change it
# with its copies in the test, docs/setup/entra-tenant-setup.md and apps/api/bruno/environments/{Dev,Preview}.bru.
dev_apps_domain=purplemoss-f382ca6c.westeurope.azurecontainerapps.io
# platform-staff-access-dev's application (client) id.
registration_url="https://graph.microsoft.com/v1.0/applications(appId='13e5493d-8dec-4a9a-8c9f-af4d6685836d')"

# The label is filtered in jq, not with --label, which reads GitHub's search index and can miss a label just added.
preview_pull_numbers=$(gh pr list --repo "$GITHUB_REPOSITORY" --state open --limit 1000 --json number,labels \
  --jq '[.[] | select(any(.labels[]; .name == "preview")) | .number]')
# Only web.redirectUris: the registration's other web settings are left to Graph's merge of a partial web.
body=$(jq -c --arg dev_apps_domain "$dev_apps_domain" '{web: {redirectUris: (
  ["https://ca-dev-platform-admin.\($dev_apps_domain)/auth/callback", "https://admin.finobo.dev/auth/callback"] +
  map("https://ca-dev-platform-pr\(.)-admin.\($dev_apps_domain)/auth/callback"))}}' <<< "$preview_pull_numbers")

az rest --method PATCH --url "$registration_url" --body "$body" --output none
echo "dev's staff registration now has the callbacks of dev's admin app, the local one and pull requests $preview_pull_numbers"
