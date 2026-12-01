#!/usr/bin/env bash
# Start a session D-Bus and gnome-keyring inside the devcontainer so Claude
# Code's libsecret-backed secureStorage can persist MCP OAuth tokens (e.g. the
# Atlassian server). Without these, the binary logs "libsecret not available"
# and sensitive tokens live in memory only — they vanish on every restart.
#
# Idempotent — safe to run on every container start.
# The keyring DB lives at $HOME/.local/share/keyrings, which is bind-mounted
# from ~/.claude-keyrings-devcontainer on the host (see docker-compose.yml).
#
# The keyring is unlocked with an empty password, the standard headless-CI
# pattern. That's "obfuscated, not encrypted" — equivalent in spirit to the
# plaintext credentials Claude Code already writes to ~/.claude/.credentials.json.
set -euo pipefail

# Must match containerEnv.DBUS_SESSION_BUS_ADDRESS in devcontainer.json.
DBUS_ADDR_PATH="/tmp/dbus-session.sock"
DBUS_ADDR="unix:path=${DBUS_ADDR_PATH}"
KEYRING_DIR="$HOME/.local/share/keyrings"
KEYRING_NAME="login"

mkdir -p "$KEYRING_DIR"

# Pre-create an empty-password keyring on first run. gnome-keyring won't create
# one on demand from libsecret callers without a graphical prompter, so we seed
# the files directly. Subsequent runs reuse the persisted DB from the bind-mount.
if [ ! -f "${KEYRING_DIR}/${KEYRING_NAME}.keyring" ]; then
  echo "==> Seeding empty-password keyring at ${KEYRING_DIR}/${KEYRING_NAME}.keyring"
  printf '%s' "$KEYRING_NAME" > "${KEYRING_DIR}/default"
  cat > "${KEYRING_DIR}/${KEYRING_NAME}.keyring" <<'EOF'
[keyring]
display-name=login
ctime=0
mtime=0
lock-on-idle=false
lock-after=false
EOF
  chmod 600 "${KEYRING_DIR}/${KEYRING_NAME}.keyring"
fi

# Start the session D-Bus at a fixed socket path so any shell that inherits
# DBUS_SESSION_BUS_ADDRESS from containerEnv can talk to it. Skip if it's
# already running.
if [ ! -S "$DBUS_ADDR_PATH" ]; then
  rm -f "$DBUS_ADDR_PATH"
  echo "==> Starting session D-Bus at $DBUS_ADDR"
  dbus-daemon --session --address="$DBUS_ADDR" --fork --nosyslog
  # Wait for the socket to appear.
  for _ in $(seq 1 20); do
    [ -S "$DBUS_ADDR_PATH" ] && break
    sleep 0.1
  done
fi
export DBUS_SESSION_BUS_ADDRESS="$DBUS_ADDR"

# Start gnome-keyring-daemon (Secret Service component only). It registers on
# the session bus above. --unlock with empty stdin auto-unlocks the login
# keyring we seeded.
if ! pgrep -fa "gnome-keyring-daemon.*--components=secrets" >/dev/null 2>&1; then
  echo "==> Starting gnome-keyring-daemon (Secret Service)"
  printf '' | gnome-keyring-daemon --daemonize --unlock --components=secrets >/dev/null
else
  echo "==> gnome-keyring-daemon already running"
fi
