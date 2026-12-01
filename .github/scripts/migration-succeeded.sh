#!/usr/bin/env bash
# Whether a migrations job's latest execution ran IMAGE and succeeded. The job's template and its tag are
# written when it is deployed, before it runs, so only its executions say the migration happened. Runs after
# azure/login. Usage: migration-succeeded.sh <job> <resource-group> <image>
# Exits 0 when it did, 1 when it did not (the reason on stderr), 2 when the executions cannot be read.
set -euo pipefail

job=$1
resource_group=$2
image=$3
if ! last=$(az containerapp job execution list --name "$job" --resource-group "$resource_group" \
  --query "sort_by([], &properties.startTime)[-1].{status: properties.status, image: properties.template.containers[0].image}" \
  --output json); then
  echo "$job's executions in $resource_group could not be read" >&2
  exit 2
fi
if [ "$(jq -r '.status // empty' <<< "$last")" != Succeeded ] || [ "$(jq -r '.image // empty' <<< "$last")" != "$image" ]; then
  echo "$job last ran $(jq -c . <<< "$last"), not a success of $image" >&2
  exit 1
fi
