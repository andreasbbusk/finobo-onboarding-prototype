#!/usr/bin/env bash
#
# `az bicep build` exits 0 on Warning diagnostics (BCP081, BCP089). This script
# treats any Warning or Error as failure.

set -uo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")"

if ! command -v az >/dev/null 2>&1; then
  echo "bicep lint: the Azure CLI ('az') is not on PATH." >&2
  echo "It provides the Bicep compiler that is this package's entire lint step. The devcontainer" >&2
  echo "installs it (the azure-cli feature, with installBicep), so a rebuild is the fix inside it;" >&2
  echo "outside one, install az. Skipping would report success having checked nothing." >&2
  exit 1
fi

# Unused today. Kept so a later readEnvironmentVariable() fails on the template, not the env.
export FINOBO_IMAGE_TAG="${FINOBO_IMAGE_TAG:-lint-only}"

failures=0

check_clean() {
  local description="$1"
  shift
  local output
  output="$("$@" 2>&1 >/dev/null)"
  local status=$?
  if [[ $status -ne 0 || -n "$(grep -E ' : (Warning|Error) ' <<<"$output")" ]]; then
    printf 'FAIL  %s\n' "$description"
    printf '%s\n' "$output" | sed 's/^/        /'
    failures=$((failures + 1))
  else
    printf 'ok    %s\n' "$description"
  fi
}

# Floors, not exact counts. An empty find would otherwise report success.
# The AVM job module is a registry reference `find` cannot count.
minimum_templates=20
minimum_parameter_files=4

check_at_least() {
  local description="$1"
  local actual="$2"
  local minimum="$3"
  if ((actual < minimum)); then
    printf 'FAIL  %s — checked %d, expected at least %d\n' "$description" "$actual" "$minimum"
    failures=$((failures + 1))
  else
    printf 'ok    %s — checked %d, at least %d expected\n' "$description" "$actual" "$minimum"
  fi
}

templates_checked=0
parameter_files_checked=0

while IFS= read -r file; do
  check_clean "build   ${file}" az bicep build --file "$file" --stdout
  templates_checked=$((templates_checked + 1))
done < <(find . -name '*.bicep' | sort)

while IFS= read -r file; do
  check_clean "params  ${file}" az bicep build-params --file "$file" --stdout
  parameter_files_checked=$((parameter_files_checked + 1))
done < <(find params -name '*.bicepparam' | sort)

check_at_least "templates discovered" "$templates_checked" "$minimum_templates"
check_at_least "parameter files discovered" "$parameter_files_checked" "$minimum_parameter_files"

echo
if [[ $failures -eq 0 ]]; then
  echo "bicep: templates compile and lint clean."
  exit 0
fi
echo "bicep: ${failures} check(s) failed."
exit 1
