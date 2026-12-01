#!/usr/bin/env bash
# Writes docs/database-erd.md from the local Postgres container.
# Application tables live in the platform schema of the postgres database.
# Defaults match .devcontainer/docker-compose.yml. Do not point this at Azure.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"

DB_HOST="${DB_HOST:-127.0.0.1}"
DB_PORT="${DB_PORT:-8422}"
DB_NAME="${DB_NAME:-postgres}"
DB_SCHEMA="${DB_SCHEMA:-platform}"
DB_USER="${DB_USER:-postgres}"
DB_PASSWORD="${DB_PASSWORD:-postgres}"

export DB_HOST DB_PORT DB_NAME DB_SCHEMA DB_USER
export PGPASSWORD="$DB_PASSWORD"

if ! psql "postgres://${DB_USER}@${DB_HOST}:${DB_PORT}/${DB_NAME}?sslmode=disable" -c "select 1" >/dev/null 2>&1; then
  echo "Cannot reach local PostgreSQL at ${DB_HOST}:${DB_PORT}, database ${DB_NAME}." >&2
  echo "The container finobo-postgres must be running. This script does not use Azure." >&2
  exit 1
fi

python3 "$ROOT/scripts/generate-database-erd.py"

test -s "$ROOT/docs/database-erd.md"
test -s "$ROOT/docs/database-erd.mmd"
grep -q 'erDiagram' "$ROOT/docs/database-erd.md"
grep -q '^erDiagram$' "$ROOT/docs/database-erd.mmd"
