#!/usr/bin/env bash
# Checks needs-release.sh with gh stubbed: .github/scripts/needs-release.test.sh
set -euo pipefail

script=$(cd "$(dirname "$0")" && pwd)/needs-release.sh
stubs=$(mktemp -d)
trap 'rm -rf "$stubs"' EXIT

# The stub answers with JSON built from these and applies the caller's --jq filter, as gh does.
# DEPLOYMENTS: "id sha" lines, newest first. STATES: "id state" lines. RUNS: "run id path conclusion"
# lines; every deployment's status names run 7 unless RUN_OF holds "id run" lines. FILES: changed paths,
# one per line, or "new old" for a move; STATUS is the compare status (default ahead). FAIL names the
# call that fails: deployments, statuses, runs or compare.
cat > "$stubs/gh" << 'STUB'
#!/usr/bin/env bash
lines() { jq -Rn '[inputs | select(. != "") | split(" ")]'; } # stdin's lines as arrays of words
case "$2" in
  */deployments\?*) [ "${FAIL:-}" = deployments ] && exit 1
    json=$(lines <<< "$DEPLOYMENTS" | jq 'map({id: (.[0] | tonumber), sha: .[1]})') ;;
  */statuses\?*) [ "${FAIL:-}" = statuses ] && exit 1
    id=${2#*/deployments/}; id=${id%%/*}; run=$(awk -v id="$id" '$1 == id { print $2 }' <<< "${RUN_OF:-}")
    json=$(lines <<< "$STATES" | jq --arg id "$id" --arg run "${run:-7}" \
      'map(select(.[0] == $id) | {state: .[1], log_url: "https://github.com/o/r/actions/runs/\($run)/job/9"})') ;;
  */actions/runs/*) [ "${FAIL:-}" = runs ] && exit 1
    json=$(lines <<< "$RUNS" | jq -e --arg run "${2##*/}" \
      'map(select(.[0] == $run) | {path: .[1], conclusion: .[2]}) | first') || exit 1 ;;
  */compare/*) [ "${FAIL:-}" = compare ] && exit 1
    json=$(lines <<< "$FILES" | jq --arg status "${STATUS:-ahead}" \
      '{status: $status, files: map({filename: .[0]} + if .[1] then {previous_filename: .[1]} else {} end)}') ;;
  *) echo "unexpected gh $*" >&2; exit 1 ;;
esac
[ "$3" = --jq ] || { echo "unexpected gh $*" >&2; exit 1; }
jq -r "$4" <<< "$json"
STUB
chmod +x "$stubs/gh"
export PATH="$stubs:$PATH" GITHUB_REPOSITORY=owner/repo GITHUB_OUTPUT="$stubs/out" SHA=new EVENT=workflow_run FAIL=

failures=0
expect() { # expect <name> <release=true|release=false|error>, with the stub's inputs in the environment
  local got=error
  rm -f "$GITHUB_OUTPUT"
  "$script" > /dev/null 2>&1 && got=$(cat "$GITHUB_OUTPUT")
  if [ "$got" = "$2" ]; then echo "ok   $1"; else echo "FAIL $1: wanted $2, got $got"; failures=$((failures + 1)); fi
}

export DEPLOYMENTS=$'3 old\n2 old\n1 older' STATES=$'3 success\n2 success\n1 failure' RUN_OF=
export RUNS=$'7 .github/workflows/release-staging.yml success\n8 .github/workflows/deploy-infrastructure.yml success\n9 .github/workflows/release-staging.yml null'
FILES=$'docs/build-infra.md\nREADME.md\napps/web/AGENTS.md\napps/web/README.md\n.agents/skills/x/SKILL.md\nbicep/README.md' \
  expect "only docs changed since prod" release=false
FILES=$'docs/build-infra.md\napps/web/src/app.tsx' expect "app code changed" release=true
FILES='apps/web/src/content/terms.md' expect "Markdown inside an app" release=true
FILES='.github/workflows/release-staging.yml' expect "a workflow changed" release=true
FILES='bicep/smoke.mjs' expect "the smoke test changed" release=true
STATUS=diverged FILES='docs/a.md' expect "staging is not simply ahead of prod's commit" release=true
FILES=$(seq -f 'docs/%g.md' 300) expect "300 files, the most the compare API lists" release=true
FILES=$(seq -f 'docs/%g.md' 299) expect "299 doc files" release=false
FILES='docs/x.pdf apps/web/public/x.pdf' expect "a file moved out of an app into docs" release=true
EVENT=workflow_dispatch FILES='docs/a.md' expect "a ci run dispatched on staging" release=true
FILES='' expect "nothing changed" release=false
STATES=$'3 success\n2 failure' FILES='docs/a.md' expect "prod's newest release failed partway" release=true
STATES=$'3 in_progress\n2 success' FILES='docs/a.md' expect "prod's newest release is still running" release=true
DEPLOYMENTS='' FILES='docs/a.md' expect "prod has no deployment" release=true
FAIL=deployments FILES='docs/a.md' expect "deployments cannot be read" release=true
FAIL=statuses FILES='docs/a.md' expect "a status cannot be read" release=true
RUN_OF='3 8' FILES='docs/a.md' expect "a prod infra dispatch deployed prod's newest commit" release=true
RUN_OF='2 9' FILES='docs/a.md' expect "the release-staging run that deployed it is still running" release=true
RUN_OF='3 404' FILES='docs/a.md' expect "the run that deployed it is not found" release=true
FAIL=runs FILES='docs/a.md' expect "the run that deployed it cannot be read" release=true
FAIL=compare FILES='docs/a.md' expect "the commits cannot be compared" release=true

[ "$failures" -eq 0 ]
