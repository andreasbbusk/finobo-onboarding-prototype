#!/usr/bin/env bash
# Checks run-container-apps-job.sh with az and sleep stubbed: .github/scripts/run-container-apps-job.test.sh
# The az stub returns what each --query would; the queries themselves are Azure's to evaluate.
set -euo pipefail

script=$(cd "$(dirname "$0")" && pwd)/run-container-apps-job.sh
stubs=$(mktemp -d)
trap 'rm -rf "$stubs"' EXIT

# STATUSES is the answer to each poll in turn, space-separated; `fail` makes that poll exit 1.
cat > "$stubs/az" << 'STUB'
#!/usr/bin/env bash
case "$*" in
  "containerapp job start"*) echo "${EXECUTION-job-abc}" ;;
  "containerapp job execution list"*)
    n=$(($(cat "$POLLS_FILE" 2> /dev/null || echo 0) + 1))
    echo "$n" > "$POLLS_FILE"
    answer=$(echo "$STATUSES" | cut -d' ' -f"$n")
    [ "$answer" = fail ] && exit 1
    echo "$answer"
    ;;
  "monitor log-analytics workspace show"*) echo "${WORKSPACE-ws-id}" ;;
  "monitor log-analytics query"*) echo "${LOG_LINES-}" ;;
  *) echo "unexpected az $*" >&2; exit 1 ;;
esac
STUB
printf '#!/usr/bin/env bash\n' > "$stubs/sleep"
chmod +x "$stubs/az" "$stubs/sleep"
export PATH="$stubs:$PATH" GITHUB_OUTPUT="$stubs/out" POLLS_FILE="$stubs/polls"

failures=0
# expect <name> <exit code> <status output> [text the output must contain]
expect() {
  rm -f "$GITHUB_OUTPUT" "$POLLS_FILE"
  local code=0 output
  output=$("$script" caj-test rg-test log-test 3 2>&1) || code=$?
  local status
  status=$(sed -n 's/^status=//p' "$GITHUB_OUTPUT" 2> /dev/null) || true
  if [ "$code" = "$2" ] && [ "$status" = "$3" ] && [[ "$output" == *"${4:-}"* ]]; then
    echo "ok   $1"
  else
    echo "FAIL $1: wanted exit $2, status '$3', output containing '${4:-}'; got exit $code, status '$status'"
    echo "$output" | sed 's/^/     /'
    failures=$((failures + 1))
  fi
}

STATUSES="Running Succeeded" LOG_LINES=never expect "a success prints no log" 0 Succeeded
STATUSES="Running Failed" LOG_LINES="line from the job" expect "a failure prints the log" 0 Failed "line from the job"
STATUSES="fail Succeeded" expect "a failed poll does not end the wait" 0 Succeeded "attempt 1: job-abc is query-failed"
STATUSES="Running Running Running Running" LOG_LINES="still going" expect "the wait gives up after its polls" 0 Running "still going"
STATUSES="Failed" WORKSPACE="" expect "an unreadable workspace only warns" 0 Failed "::warning::log-test could not be read"
STATUSES="Failed" expect "no ingested lines only warns" 0 Failed "no console log lines were ingested"
EXECUTION="" expect "a job that reports no execution fails" 1 "" "nothing to wait for"

[ "$failures" = 0 ] || exit 1
