#!/usr/bin/env bash
# Checks is-staging-tip.sh with gh stubbed: .github/scripts/is-staging-tip.test.sh
set -euo pipefail

script=$(cd "$(dirname "$0")" && pwd)/is-staging-tip.sh
stubs=$(mktemp -d)
trap 'rm -rf "$stubs"' EXIT

cat > "$stubs/gh" << 'STUB'
#!/usr/bin/env bash
[ "$*" = "api repos/owner/repo/branches/staging --jq .commit.sha" ] || { echo "unexpected gh $*" >&2; exit 1; }
[ "$TIP" = fail ] && exit 1
echo "$TIP"
STUB
chmod +x "$stubs/gh"
export PATH="$stubs:$PATH" GITHUB_REPOSITORY=owner/repo GITHUB_OUTPUT="$stubs/out" \
  SHA=0123456789abcdef0123456789abcdef01234567

failures=0
expect() { # expect <name> <tip=true|tip=false|error>, with the stub's TIP in the environment
  local got=error
  rm -f "$GITHUB_OUTPUT"
  "$script" > /dev/null 2>&1 && got=$(cat "$GITHUB_OUTPUT")
  if [ "$got" = "$2" ]; then echo "ok   $1"; else echo "FAIL $1: wanted $2, got $got"; failures=$((failures + 1)); fi
}

TIP=$SHA expect "the commit is staging's tip" tip=true
TIP=89abcdef0123456789abcdef0123456789abcdef expect "staging has a newer commit" tip=false
TIP=fail expect "staging cannot be read" error

[ "$failures" -eq 0 ]
