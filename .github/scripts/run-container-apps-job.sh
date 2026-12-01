#!/usr/bin/env bash
# Starts a Manual-trigger Container Apps job once, waits for the execution to finish, and prints its
# console log unless it succeeded. deploy-migrations.yml and smoke-staging.yml run their jobs with it,
# after azure/login. Usage: run-container-apps-job.sh <job> <resource-group> <workspace> <polls>
# <workspace> is the environment's Log Analytics workspace name; <polls> are 10 s apart.
# Writes `execution` and `status` to $GITHUB_OUTPUT. Exits 1 only when the job cannot be started:
# the status is the caller's to judge, so each workflow can say what a failure means for its release.
set -euo pipefail

job=$1
resource_group=$2
workspace_name=$3
polls=$4

execution=$(az containerapp job start \
  --name "$job" \
  --resource-group "$resource_group" \
  --query name \
  --output tsv)
if [ -z "$execution" ]; then
  echo "::error::$job was deployed but reported no execution name when started, so there is nothing to wait for."
  exit 1
fi
echo "started $execution"
echo "execution=$execution" >> "$GITHUB_OUTPUT"

# ARM success is not the job's success; only the execution status carries its exit code.
status=""
for attempt in $(seq 1 "$polls"); do
  # One failed poll must not end the wait under set -e; it is not terminal, so the loop goes on.
  status=$(az containerapp job execution list \
    --name "$job" \
    --resource-group "$resource_group" \
    --query "[?name=='$execution'].properties.status | [0]" \
    --output tsv) || status="query-failed"
  echo "attempt $attempt: $execution is ${status:-unknown}"
  case "$status" in
    Succeeded | Failed | Stopped | Degraded)
      break
      ;;
  esac
  sleep 10
done
echo "status=$status" >> "$GITHUB_OUTPUT"

# Any status but Succeeded, including a timed-out wait: a failure is unreadable without these lines.
# A success skips it, because waiting out ingestion costs minutes every run.
if [ "$status" = Succeeded ]; then
  exit 0
fi
workspace=$(az monitor log-analytics workspace show \
  --resource-group "$resource_group" \
  --workspace-name "$workspace_name" \
  --query customerId \
  --output tsv) || true
if [ -z "${workspace:-}" ]; then
  echo "::warning::$workspace_name could not be read, so the job's console log is not reproduced here. Read it in the portal: $job → Execution history."
  exit 0
fi
# Ingestion lags by a minute or two, so an empty first read is normal.
for attempt in $(seq 1 10); do
  lines=$(az monitor log-analytics query \
    --workspace "$workspace" \
    --analytics-query "ContainerAppConsoleLogs | where JobName == '$job' | where ContainerGroupName startswith '$execution' | order by TimeGenerated asc | project TimeGenerated, Log" \
    --output tsv) || true
  if [ -n "${lines:-}" ]; then
    echo "$lines"
    exit 0
  fi
  echo "attempt $attempt: no log lines ingested yet"
  sleep 15
done
echo "::warning::no console log lines were ingested for $execution within the wait. The execution's status is authoritative; the log may still appear in Log Analytics later."
