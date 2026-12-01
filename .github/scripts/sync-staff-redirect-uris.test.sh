#!/usr/bin/env bash
# Checks sync-staff-redirect-uris.sh with gh and az stubbed: .github/scripts/sync-staff-redirect-uris.test.sh
set -euo pipefail

script=$(cd "$(dirname "$0")" && pwd)/sync-staff-redirect-uris.sh
stubs=$(mktemp -d)
trap 'rm -rf "$stubs"' EXIT

# gh applies its --jq filter to the pull requests in $stubs/pulls, or fails with GH_FAILS set; az writes a
# PATCH's body to $stubs/patch.
cat > "$stubs/gh" << STUB
#!/usr/bin/env bash
[ -z "\${GH_FAILS:-}" ] || exit 1
jq -c "\$(printf '%s\n' "\$@" | grep -A1 -x -- --jq | tail -1)" "$stubs/pulls"
STUB
cat > "$stubs/az" << STUB
#!/usr/bin/env bash
printf '%s\n' "\$@" | grep -A1 -x -- --body | tail -1 > "$stubs/patch"
STUB
chmod +x "$stubs/gh" "$stubs/az"
export PATH="$stubs:$PATH" GITHUB_REPOSITORY=owner/repo

dev_apps_domain=purplemoss-f382ca6c.westeurope.azurecontainerapps.io
permanent="\"https://ca-dev-platform-admin.$dev_apps_domain/auth/callback\",\"https://admin.finobo.dev/auth/callback\""
preview() { echo "\"https://ca-dev-platform-pr$1-admin.$dev_apps_domain/auth/callback\""; }

failures=0
fail() { echo "FAIL $1"; failures=$((failures + 1)); }
run() { # run <pull requests>
  echo "$1" > "$stubs/pulls"
  rm -f "$stubs/patch"
  "$script" > /dev/null 2>&1
}
patched() { cat "$stubs/patch" 2> /dev/null || true; }
check() { # check <name> <pull requests> <expected redirect URIs, comma-separated>
  if ! run "$2"; then fail "$1: the script failed"; elif [ "$(patched)" = "{\"web\":{\"redirectUris\":[$3]}}" ]; then
    echo "ok   $1"
  else
    fail "$1: patched '$(patched)'"
  fi
}
refuses() { # refuses <name> <pull requests>
  if run "$2"; then fail "$1: the script succeeded"; elif [ -n "$(patched)" ]; then fail "$1: it patched"; else
    echo "ok   $1"
  fi
}

labelled='{"number":12,"labels":[{"name":"preview"}]},{"number":7,"labels":[{"name":"bug"},{"name":"preview"}]}'
check "every open pull request with the label, after the permanent two" \
  "[$labelled,{\"number\":9,\"labels\":[{\"name\":\"bug\"}]}]" "$permanent,$(preview 12),$(preview 7)"
check "no previews leaves the permanent two" '[{"number":9,"labels":[]}]' "$permanent"
check "no open pull requests leaves the permanent two" '[]' "$permanent"
GH_FAILS=1 refuses "a failed read" "[$labelled]"

[ "$failures" = 0 ] || exit 1
