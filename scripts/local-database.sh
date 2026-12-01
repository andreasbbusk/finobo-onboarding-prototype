#!/usr/bin/env bash
# Raises the local database, applies the platform schema to it, hands the
# application role the password `appsettings.Development.json` expects, and
# rewrites the database diagram from the schema it just applied.
set -euo pipefail

readonly ROOT="$(cd "$(dirname "$0")/.." && pwd)"
readonly COMPOSE_FILE=".devcontainer/docker-compose.yml"
# Same variables and defaults as the compose file, so this reaches the container it raises.
readonly DATABASE_CONTAINER="${FINOBO_DB_CONTAINER:-finobo-postgres}"
readonly DATABASE_PORT="${FINOBO_DB_PORT:-8422}"
readonly LOCAL_DATABASE="Host=127.0.0.1;Port=$DATABASE_PORT;Database=postgres;Username=postgres;Password=postgres"

# Checked before the schema run, so a missing export fails fast.
if [ -z "${FINOBO_APP_PASSWORD:-}" ]; then
  echo "FINOBO_APP_PASSWORD is not set, so finobo_app would end up with no password and the"
  echo "API could not connect. Export it with the value from appsettings.Development.json."
  exit 1
fi

cd "$ROOT"

docker compose --file "$COMPOSE_FILE" up --detach --wait postgres

cd apps/api

ConnectionStrings__Platform="$LOCAL_DATABASE" \
  dotnet run --project tools/FinoboPlatform.Migrator -- --seed

docker exec "$DATABASE_CONTAINER" psql --username postgres --command \
  "alter role finobo_app with password '$FINOBO_APP_PASSWORD'"

# The diagram is read from this database, so it has to follow the schema run.
DB_HOST=127.0.0.1 DB_PORT="$DATABASE_PORT" "$ROOT/scripts/generate-database-erd.sh"
