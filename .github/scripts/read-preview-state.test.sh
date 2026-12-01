#!/usr/bin/env bash
# Checks read-preview-state.sh with az stubbed: .github/scripts/read-preview-state.test.sh
# The stub returns what each --query would; the queries themselves are Azure's to evaluate.
set -euo pipefail

script=$(cd "$(dirname "$0")" && pwd)/read-preview-state.sh
stubs=$(mktemp -d)
trap 'rm -rf "$stubs"' EXIT
sha=0123456789abcdef0123456789abcdef01234567
image=crtest.azurecr.io/finobo/migrator@sha256:aaaa

cat > "$stubs/az" << 'STUB'
#!/usr/bin/env bash
case "$*" in
  "containerapp list"*) echo "${APPS:-[]}" ;;
  "containerapp job list"*) echo "${JOB:-null}" ;;
  "containerapp job execution list"*) echo "${LAST:-null}" ;;
  "postgres flexible-server db list"*) echo "${DATABASE:-}" ;;
  *) echo "unexpected az $*" >&2; exit 1 ;;
esac
STUB
chmod +x "$stubs/az"
export PATH="$stubs:$PATH" PULL_REQUEST=7

failures=0
expect() { # expect <name> <expected lines...>, with the stub's answers in the environment
  local name=$1 got
  shift
  got=$("$script" 2> /dev/null)
  for line in "$@"; do
    if ! grep -qx -- "$line" <<< "$got"; then
      echo "FAIL $name: wanted $line, got:"
      echo "$got"
      failures=$((failures + 1))
      return
    fi
  done
  echo "ok   $name"
}

expect "nothing there" api-exists=false web-exists=false database-exists=false api-sha= migrated-sha= api-url= other-apis=

APPS='[{"name":"ca-dev-platform-pr7-api","imageTag":"pr-7-'$sha'","fqdn":"pr7.example","latest":"r2","ready":"r2"},
       {"name":"ca-dev-platform-pr7-web","imageTag":null,"fqdn":"w.example"},
       {"name":"ca-dev-platform-pr12-api","imageTag":"pr-12-x","fqdn":null},
       {"name":"ca-dev-platform-pr12-web","imageTag":null,"fqdn":null}]' \
  expect "an API and a web app" api-exists=true web-exists=true api-sha=$sha api-url=https://pr7.example \
  "other-apis=ca-dev-platform-pr12-api"

APPS='[{"name":"ca-dev-platform-pr7-api","imageTag":"pr-7-'$sha'","fqdn":"pr7.example","latest":"r2","ready":"r1"}]' \
  expect "an API whose newest revision is not ready" api-exists=true api-sha=

APPS='[{"name":"ca-dev-platform-pr7-api","imageTag":"pr-7-'$sha'","fqdn":"pr7.example","latest":null,"ready":null}]' \
  expect "an API with no revision" api-exists=true api-sha=

export DATABASE=platform_pr7 JOB='{"tag":"pr-7-'$sha'","image":"'$image'"}'
LAST='{"status":"Succeeded","image":"'$image'"}' \
  expect "a migration that succeeded with the job's image" database-exists=true migrated-sha=$sha

LAST='{"status":"Failed","image":"'$image'"}' expect "a failed migration" migrated-sha=

LAST='{"status":"Succeeded","image":"crtest.azurecr.io/finobo/migrator@sha256:bbbb"}' \
  expect "a success of an older image" migrated-sha=

LAST=null expect "a job that never ran" migrated-sha=

if PULL_REQUEST=07 "$script" > /dev/null 2>&1; then
  echo "FAIL accepted pull request 07"
  failures=$((failures + 1))
else
  echo "ok   refuses pull request 07"
fi

[ "$failures" = 0 ] || exit 1
