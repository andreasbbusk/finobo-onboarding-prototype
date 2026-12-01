#!/usr/bin/env bash
# Runs `turbo dev` (arguments pass through) behind Caddy, which serves each app on
# https://<name>.finobo.dev from the root Caddyfile. Caddy keeps running when this stops, so a
# second dev command never loses it; `caddy stop` ends it.
set -euo pipefail

cd "$(dirname "$0")/.."

# *.finobo.dev points at the host, so Caddy runs there: .devcontainer/init.cjs starts it.
if [ -n "${REMOTE_CONTAINERS:-}${CODESPACES:-}" ] || [ -f /.dockerenv ]; then
  echo "In a container: Caddy runs on the host, in front of the forwarded ports."
  exec pnpm exec turbo dev "$@"
fi

./scripts/caddy.sh
exec pnpm exec turbo dev "$@"
