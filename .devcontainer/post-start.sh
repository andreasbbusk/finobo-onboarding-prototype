#!/usr/bin/env bash
set -euo pipefail

cd /workspaces/finobo

bash .devcontainer/fix-volume-permissions.sh

# NOTE: the old bruno chown + default-ACL workaround was removed here.
# It existed because the container ran as root, so Bruno collection files it wrote
# became root-owned and the host Bruno desktop app (running as the uid-1000 user)
# couldn't save them. The container now runs as the non-root `node` user, uid-matched
# to the host via updateRemoteUserUID, so in-container writes are already owned by the
# developer and the host app can write them directly — no ownership fix-up needed.

# Bring up the session D-Bus + gnome-keyring so Claude Code's libsecret-backed
# secureStorage persists MCP OAuth tokens across restarts.
bash .devcontainer/start-keyring.sh

WEB_ENV="apps/web/.env.local"
# The .NET backend configures itself from this gitignored file, not from a dotenv
# file — so it is seeded but never rewritten below: it also carries a DB password
# and a hand-picked TrustedProxy secret that no script can derive, and a
# half-written copy would look configured while every dependency-backed route 500s.
API_SETTINGS="apps/api/src/FinoboPlatform.Api/appsettings.Development.json"

# Seed env files from templates on first run.
[ -f "$WEB_ENV" ] || cp apps/web/.env.example "$WEB_ENV"
[ -f "$API_SETTINGS" ] || cp "apps/api/src/FinoboPlatform.Api/appsettings.Development.example.json" "$API_SETTINGS"

# Wait for the inner Docker daemon (docker-in-docker) before using it.
echo "==> Waiting for the Docker daemon"
DOCKER_READY=false
for _ in $(seq 1 30); do
  if docker info >/dev/null 2>&1; then
    DOCKER_READY=true
    break
  fi
  sleep 1
done
if [ "$DOCKER_READY" = "false" ]; then
  echo "==> ERROR: Docker daemon did not become ready within 30 s — aborting." >&2
  exit 1
fi

# The container only: the schema needs FINOBO_APP_PASSWORD, which no script can derive.
echo "==> Starting the development database"
docker compose --file .devcontainer/docker-compose.yml up --detach --wait postgres

echo "==> $API_SETTINGS holds only per-developer values. See apps/api/AGENTS.md."

# No mount point: the API publishes every path at the root.
grep -q "^API_URL=" "$WEB_ENV" || echo "API_URL=http://localhost:4001" >>"$WEB_ENV"

# Restarts so the just-written env loads. The pattern is the pnpm script name, because
# `pkill -f` on the underlying command would also kill other workspaces running that tool.
start_dev() {
  local name="$1" pattern="$2" log="$3" script="$4"
  if pkill -f "$pattern" 2>/dev/null; then
    echo "==> Stopping existing $name dev server (restarting to load refreshed env)"
    sleep 1
  fi
  echo "==> Starting $name dev server in the background"
  setsid nohup pnpm "$script" >"$log" 2>&1 </dev/null &
}

start_dev "Web" "dev:web" "/tmp/finobo-dev-web.log" "dev:web"

echo ""
echo "Web:  http://localhost:3000              (logs: tail -f /tmp/finobo-dev-web.log)"
echo ""
# Not started: the API is outside the pnpm workspace and needs $API_SETTINGS filled in first.
echo "Schema:  export FINOBO_APP_PASSWORD, then  pnpm dev:infra   (once per database)"
echo "API:     not started. From apps/api:  dotnet run --project src/FinoboPlatform.Api"
echo "         then http://localhost:4001/health"
echo ""
echo "Other targets on demand:  pnpm dev:storybook"
