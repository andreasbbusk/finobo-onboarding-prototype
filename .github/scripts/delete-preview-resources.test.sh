#!/usr/bin/env bash
# Checks delete-preview-resources.sh with az stubbed: .github/scripts/delete-preview-resources.test.sh
set -euo pipefail

script=$(cd "$(dirname "$0")" && pwd)/delete-preview-resources.sh
stubs=$(mktemp -d)
trap 'rm -rf "$stubs"' EXIT

# SHOW=present|absent|broken decides what `show` answers; DELETE_FAILS names one resource whose delete fails.
cat > "$stubs/az" << STUB
#!/usr/bin/env bash
echo "\$*" >> "$stubs/calls"
case "\$*" in
  *" show "*)
    case "\${SHOW:-present}" in
      present) exit 0 ;;
      absent) echo "(ResourceNotFound) not found" >&2; exit 1 ;;
      *) echo "(AuthorizationFailed) no" >&2; exit 1 ;;
    esac ;;
  *" delete "*) [[ "\$*" == *"--name \${DELETE_FAILS:-none} "* ]] && exit 1; exit 0 ;;
  "servicebus queue list"*)
    [ -n "\${QUEUE_LIST_FAILS:-}" ] && { echo "(AuthorizationFailed) no" >&2; exit 1; }
    printf '%s\n' sbq-hubspot-upload sbq-hubspot-upload-pr7 sbq-meeting-invitations-pr7 sbq-meeting-invitations-pr17 ;;
esac
STUB
chmod +x "$stubs/az"
export PATH="$stubs:$PATH"

failures=0
fail() { echo "FAIL $1"; failures=$((failures + 1)); }
check() { # check <name> <expected deletes> [actual deletes]
  if [ "${3-$(deletes)}" = "$2" ]; then echo "ok   $1"; else fail "$1: $(deletes)"; fi
}
deletes() { grep -o '^[a-z -]*delete --name [^ ]*' "$stubs/calls" 2> /dev/null || true; }
run() { rm -f "$stubs/calls"; "$script" "$@" > /dev/null 2>&1; }

if run 7 queue database job api web; then
  expected="containerapp delete --name ca-dev-platform-pr7-web
containerapp delete --name ca-dev-platform-pr7-api
containerapp job delete --name caj-dev-platform-pr7-migrate
postgres flexible-server db delete --name platform_pr7
servicebus queue delete --name sbq-hubspot-upload-pr7
servicebus queue delete --name sbq-meeting-invitations-pr7"
  check "deletes only pr7's names, both its queues, web and API first" "$expected"
else
  fail "a full removal failed"
fi

if SHOW=absent run 7 web api job database; then
  check "absent counts as deleted" "" "$(deletes | grep -v servicebus || true)"
else
  fail "absent stopped the run"
fi

if SHOW=broken run 7 web api; then fail "a failed show did not stop the run"; else
  check "a failed show deletes nothing" ""
fi

if DELETE_FAILS=ca-dev-platform-pr7-web run 7 web api database; then fail "a failed delete did not stop the run"; else
  check "a failed delete stops before the API and the database" "containerapp delete --name ca-dev-platform-pr7-web"
fi

if QUEUE_LIST_FAILS=1 run 7 queue; then fail "a failed queue list did not stop the run"; else
  check "a failed queue list deletes nothing" ""
fi

for bad in 07 7a "" "7 8"; do
  if run "$bad" web; then fail "accepted pull request '$bad'"; fi
  [ -f "$stubs/calls" ] && fail "called az for pull request '$bad'"
done
echo "ok   refuses 07, 7a, an empty number and two numbers"

if run 7 web platform; then fail "accepted the part 'platform'"; fi
[ -f "$stubs/calls" ] && fail "called az before refusing a part"
echo "ok   refuses an unknown part before calling az"

[ "$failures" = 0 ] || exit 1
