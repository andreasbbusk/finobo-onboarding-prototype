#!/usr/bin/env bash
# The health wait of deploy-entra-mail-router.yml, run after verify-revision-serving.sh.
# Reads HEALTH_URL; FAILURE_HINT, if set, ends the error with the app's likeliest cause.
set -euo pipefail

hint="${FAILURE_HINT:+ $FAILURE_HINT}"

for attempt in $(seq 1 30); do
  code=$(curl -sS -o /tmp/health.json -w '%{http_code}' --max-time 10 "$HEALTH_URL" || true)
  if [ "$code" = "200" ]; then
    echo "$HEALTH_URL answered 200: $(cat /tmp/health.json)"
    exit 0
  fi
  echo "attempt $attempt: $code"
  sleep 10
done
echo "::error::$HEALTH_URL never answered 200, even though the new revision took over traffic.$hint"
exit 1
