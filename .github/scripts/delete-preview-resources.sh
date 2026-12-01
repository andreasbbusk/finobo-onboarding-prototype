#!/usr/bin/env bash
# Deletes parts of one pull request's preview in dev, after azure/login with dev's identity:
#   delete-preview-resources.sh <pull-request> <part>...   parts: web api job database queue
# `queue` is every queue whose name ends in -pr<N>.
# Each name is previewResourceNames in bicep/modules/naming.bicep with the pr<N> qualifier, so no name
# can be dev's own app, job, `platform` database or queue. Absent counts as deleted. The parts go in
# that order whatever order they are given in, so the API is gone before anything holds its database.
set -euo pipefail

pull_request=$1
shift
# The number builds every name below, so 0375 or 375a would name another preview, or none.
if ! [[ $pull_request =~ ^[1-9][0-9]*$ ]]; then
  echo "::error::$pull_request is not a pull request number as GitHub writes it, such as 375."
  exit 1
fi
for part in "$@"; do
  case $part in
    web | api | job | database | queue) ;;
    *)
      echo "::error::$part is not a part of a preview. Give web, api, job, database or queue."
      exit 1
      ;;
  esac
done
parts=" $* "

resource_group=rg-dev-platform
# Absent is an answer; any other failure stops the run.
exists() {
  local failure
  if failure=$("$@" --output none 2>&1); then
    return 0
  fi
  if grep -q ResourceNotFound <<< "$failure"; then
    return 1
  fi
  echo "$failure" >&2
  exit 1
}

# delete_if_present <name> <az group> [flags]: delete it from the resource group, or say it was not there.
delete_if_present() {
  local name=$1 words
  read -ra words <<< "$2"
  shift 2
  if exists az "${words[@]}" show --name "$name" --resource-group "$resource_group" "$@"; then
    az "${words[@]}" delete --name "$name" --resource-group "$resource_group" "$@" --yes
    echo "deleted $name"
  else
    echo "$name was not there"
  fi
}

# `if`, not `&&`: a failed delete must stop the run under set -e.
if [[ $parts == *" web "* ]]; then delete_if_present "ca-dev-platform-pr$pull_request-web" containerapp; fi
if [[ $parts == *" api "* ]]; then delete_if_present "ca-dev-platform-pr$pull_request-api" containerapp; fi
if [[ $parts == *" job "* ]]; then delete_if_present "caj-dev-platform-pr$pull_request-migrate" "containerapp job"; fi
if [[ $parts == *" database "* ]]; then
  delete_if_present "platform_pr$pull_request" "postgres flexible-server db" --server-name psql-dev-platform-finobo
fi

if [[ $parts == *" queue "* ]]; then
  namespace=sbns-dev-platform-finobo
  # Every queue named for this pull request (upload and meeting invitations), so a preview deployed
  # before a queue was added still loses all of its own. Listed rather than shown, so absence never
  # depends on the text of a not-found error.
  # Its own assignment, so a failed list stops the run under set -e; only an empty match is fine.
  all_queues=$(az servicebus queue list --namespace-name "$namespace" --resource-group "$resource_group" \
    --query '[].name' --output tsv)
  queues=$(grep -E -- "-pr$pull_request\$" <<< "$all_queues" || true)
  for queue in $queues; do
    az servicebus queue delete --name "$queue" --namespace-name "$namespace" --resource-group "$resource_group"
    echo "deleted $queue"
  done
  [ -n "$queues" ] || echo "no queue ends in -pr$pull_request"
fi
