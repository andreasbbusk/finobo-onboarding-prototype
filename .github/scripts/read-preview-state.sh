#!/usr/bin/env bash
# What dev holds now for one pull request's preview, for plan-preview.sh. Runs after azure/login with
# dev's identity, reads PULL_REQUEST, and prints key=value lines for $GITHUB_OUTPUT:
#   api-exists, web-exists, database-exists   true or false
#   api-sha        the commit the preview's API was built from, empty when it has none
#   migrated-sha   the commit its database was last migrated from, empty when that is not known
#   api-url        the API's address, empty when it has none
#   other-apis     the other pull requests' preview APIs, which the limit of five counts
# Names are previewResourceNames in bicep/modules/naming.bicep. Lists rather than shows, so absence
# never depends on the text of a not-found error.
set -euo pipefail

if ! [[ $PULL_REQUEST =~ ^[1-9][0-9]*$ ]]; then
  echo "::error::$PULL_REQUEST is not a pull request number as GitHub writes it, such as 375." >&2
  exit 1
fi
resource_group=rg-dev-platform
api=ca-dev-platform-pr$PULL_REQUEST-api
migrate_job=caj-dev-platform-pr$PULL_REQUEST-migrate

apps=$(az containerapp list --resource-group "$resource_group" \
  --query "[?tags.pullRequest != null].{name: name, imageTag: tags.apiImageTag, fqdn: properties.configuration.ingress.fqdn, latest: properties.latestRevisionName, ready: properties.latestReadyRevisionName}" \
  --output json)
app() { jq -r --arg name "$1" ".[] | select(.name == \$name) | $2 // empty" <<< "$apps"; }

job=$(az containerapp job list --resource-group "$resource_group" \
  --query "[?name == '$migrate_job'] | [0].{tag: tags.migratorImageTag, image: properties.template.containers[0].image}" \
  --output json)
migrated_tag=$(jq -r '.tag // empty' <<< "$job")
# migrate.bicep writes the tag when it deploys the job, before the job runs. So the tag says what the
# database holds only when the latest execution ran the job's image and succeeded; otherwise it counts
# as never migrated, and plan-preview.sh resets the database.
if [ -n "$migrated_tag" ]; then
  status=0
  "$(dirname "$0")/migration-succeeded.sh" "$migrate_job" "$resource_group" "$(jq -r '.image // empty' <<< "$job")" ||
    status=$?
  case $status in
    0) ;;
    1) migrated_tag="" ;;
    *) exit "$status" ;;
  esac
fi

database=$(az postgres flexible-server db list --server-name psql-dev-platform-finobo \
  --resource-group "$resource_group" --query "[?name == 'platform_pr$PULL_REQUEST'].name | [0]" --output tsv)
# The tag is written even when the new revision never became ready and the old one still serves, so
# it names what runs only when there is a newest revision and it is the ready one; otherwise the API
# counts as never built.
api_tag=$(jq -r --arg name "$api" \
  '.[] | select(.name == $name and .latest != null and .latest == .ready) | .imageTag // empty' <<< "$apps")
fqdn=$(app "$api" .fqdn)

echo "api-exists=$([ -n "$(app "$api" .name)" ] && echo true || echo false)"
echo "web-exists=$([ -n "$(app "ca-dev-platform-pr$PULL_REQUEST-web" .name)" ] && echo true || echo false)"
echo "database-exists=$([ -n "$database" ] && echo true || echo false)"
# The tags read pr-<N>-<sha>.
echo "api-sha=${api_tag#pr-"$PULL_REQUEST"-}"
echo "migrated-sha=${migrated_tag#pr-"$PULL_REQUEST"-}"
echo "api-url=${fqdn:+https://$fqdn}"
echo "other-apis=$(jq -r --arg name "$api" \
  '[.[] | .name | select(test("^ca-dev-platform-pr[0-9]+-api$") and . != $name)] | join(" ")' <<< "$apps")"
