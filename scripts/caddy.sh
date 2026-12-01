#!/usr/bin/env bash
# Starts Caddy in the background on the root Caddyfile, unless our Caddy already runs, and trusts
# its local CA. scripts/dev.sh and the devcontainer's initializeCommand (.devcontainer/init.cjs)
# call it; Caddy keeps running afterwards, so dev commands share it. `caddy stop` ends it.
set -euo pipefail

cd "$(dirname "$0")/.."

# WSL: the browser, 127.0.0.1 and the forwarded ports are Windows', so Caddy runs on Windows,
# through WSL's interop. curl.exe ships with Windows, and only it reaches Windows' localhost.
if [ -n "${WSL_DISTRO_NAME:-}" ]; then
  caddy=caddy.exe curl=curl.exe config="$(wslpath -w Caddyfile)"
else
  caddy=caddy curl=curl config=Caddyfile
fi

# The Caddyfile sets skip_install_trust, so the trust prompt happens here, where it can be shown
# without a terminal too. On Windows, `caddy trust` asks in Windows' own certificate dialog.
# It also runs when Caddy is already up, so a cancelled prompt is asked again on the next run.
# The osascript dialog is for macOS without a terminal; everywhere else `caddy trust` asks.
trust_ca() {
  if [ "$caddy" = caddy.exe ] || [ -t 0 ] || [ "$(uname)" != Darwin ]; then
    "$caddy" trust --address localhost:2019 # a no-op when the root is already trusted
  else
    root="$(caddy environ | sed -n 's/^caddy.AppDataDir=//p')/pki/authorities/local/root.crt"
    if ! security verify-cert -c "$root" >/dev/null 2>&1; then
      osascript -e "do shell script \"security add-trusted-cert -d -r trustRoot -k /Library/Keychains/System.keychain '$root'\" with prompt \"Trust Caddy's local CA for https://*.finobo.dev\" with administrator privileges"
    fi
  fi
}

caddy_running() {
  "$curl" -sf -m 2 http://localhost:2019/config/ 2>/dev/null | grep -q '"app.finobo.dev"'
}

if caddy_running; then
  echo "Caddy is already running; using it."
  trust_ca
  exit 0
fi

if ! command -v "$caddy" >/dev/null; then
  if [ "$caddy" = caddy.exe ]; then
    echo "Installing Caddy on Windows with winget…"
    winget.exe install --exact --id CaddyServer.Caddy --accept-source-agreements --accept-package-agreements
    # WSL copies the Windows PATH when it starts, so this shell can't see caddy.exe yet.
    echo "Caddy is installed. Run 'wsl --shutdown' in Windows, then reopen the devcontainer (or rerun pnpm dev)." >&2
    exit 1
  fi
  if ! command -v brew >/dev/null; then
    echo "Caddy is not installed. Install it with your package manager: https://caddyserver.com/docs/install" >&2
    exit 1
  fi
  echo "Installing Caddy with Homebrew…"
  brew install caddy
fi

# Caddy binds 443 with SO_REUSEPORT, so a second instance starts without error and the two
# split requests at random. This check is what stops that. Windows has no SO_REUSEPORT, so
# there a busy port makes `caddy start` fail, and the log below names it.
if [ "$caddy" = caddy ]; then
  for port in 443 2019; do
    if lsof -nP -iTCP:"$port" -sTCP:LISTEN >/dev/null 2>&1; then
      echo "Port $port is already in use, so Caddy cannot start. Stop whatever holds it first:" >&2
      lsof -nP -iTCP:"$port" -sTCP:LISTEN >&2
      exit 1
    fi
  done
fi

readonly LOG=.turbo/caddy.log
mkdir -p .turbo
start_caddy() {
  if [ "$caddy" = caddy ]; then
    caddy start --config "$config" --adapter caddyfile >"$LOG" 2>&1
    return
  fi
  # Run straight from WSL, the Caddy that `caddy start` leaves behind held the script's stdout pipe
  # open (a hang), or died with WSL's console. Start-Process gives it a hidden console of its own.
  # shortcut: no quotes for cmd.exe, so a repo path with a space breaks this; quote it if one does.
  # $LOG as Windows sees it; only cmd.exe can use this path.
  local windows_log_path
  windows_log_path="$(wslpath -w .turbo)\\caddy.log"
  (cd /mnt/c && powershell.exe -NoProfile -Command "(Start-Process cmd.exe '/c caddy start --config $config --adapter caddyfile >$windows_log_path 2>&1' -WindowStyle Hidden -PassThru).WaitForExit()")
}
# Checked again after a reported start: from WSL, Caddy has started and then died at once.
if ! start_caddy || ! caddy_running; then
  echo "Caddy failed to start. Its log ($LOG):" >&2
  tail -n 20 "$LOG" >&2
  exit 1
fi

trust_ca
echo "Caddy is up on the hostnames in Caddyfile (log: $LOG)."
