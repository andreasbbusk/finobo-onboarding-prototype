#!/usr/bin/env bash
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$REPO_ROOT"

bash .devcontainer/fix-volume-permissions.sh

# Claude Code's user-level config lives at ~/.claude.json (OUTSIDE ~/.claude/),
# so the bind-mount doesn't cover it — it disappears on every container rebuild.
# Claude automatically backs it up to ~/.claude/backups/ which IS in the bind-mount,
# so we restore from the latest backup if the file is missing.
if [ ! -f "$HOME/.claude.json" ]; then
  LATEST_BACKUP=$(ls -t "$HOME/.claude/backups/.claude.json.backup."* 2>/dev/null | head -n1 || true)
  if [ -n "$LATEST_BACKUP" ]; then
    echo "==> Restoring ~/.claude.json from $LATEST_BACKUP"
    cp "$LATEST_BACKUP" "$HOME/.claude.json"
  fi
fi

# ~/.gitconfig.d/ is bind-mounted from the host (~/.gitconfig-devcontainer/).
# GIT_CONFIG_GLOBAL points to the config file inside it, so all git config --global
# writes persist across container rebuilds automatically.

# Avoid spurious diffs when the host bind-mounts into a Linux container:
# - fileMode=false: ignore exec-bit differences (relevant on Windows, harmless on macOS)
# - autocrlf=input: convert CRLF→LF on commit, leave LF on checkout (safe on all platforms)
# - safe.directory: host-mounted files may be owned by a different UID inside the container
echo "==> Configuring git defaults"
git config --global core.fileMode false
git config --global core.autocrlf input
git config --global --add safe.directory /workspaces/finobo

# Configure git credentials + identity from the gh CLI.
# Only fills in values that are missing — manual overrides survive rebuilds.
if command -v gh >/dev/null 2>&1 && gh auth status >/dev/null 2>&1; then
  echo "==> Configuring git credentials via gh CLI"
  gh auth setup-git
  if [ -z "$(git config --global user.name 2>/dev/null)" ]; then
    GH_USER=$(gh api /user --jq '.name // .login' 2>/dev/null || true)
    [ -n "$GH_USER" ] && git config --global user.name "$GH_USER"
  fi
  if [ -z "$(git config --global user.email 2>/dev/null)" ]; then
    GH_EMAIL=$(gh api /user --jq '.email // empty' 2>/dev/null || true)
    [ -n "$GH_EMAIL" ] && git config --global user.email "$GH_EMAIL"
  fi
else
  echo "==> Skipping git/gh setup (gh not authenticated — ~/.config/gh may be empty)"
fi

# Warn if identity is still incomplete — the developer needs to set it once manually.
if [ -z "$(git config --global user.name 2>/dev/null)" ] || [ -z "$(git config --global user.email 2>/dev/null)" ]; then
  echo ""
  echo "  ⚠  Git identity incomplete. Set it once (persists across rebuilds):"
  echo "     git config --global user.name \"Your Name\""
  echo "     git config --global user.email \"you@example.com\""
  echo ""
fi

# Remove any workspace-package node_modules left on the bind-mount by a host-side
# (wrong-platform) install. Root node_modules is a container-only volume; these
# package-level dirs are symlink farms that pnpm regenerates cleanly on install.
echo "==> Clearing any host-side package node_modules"
find apps packages -maxdepth 2 -name node_modules -type d -prune -exec rm -rf {} + 2>/dev/null || true

echo "==> pnpm install"
pnpm install

# A ~/.claude that no interactive session has opened yet lacks the official marketplace.
echo "==> Installing the Sentry plugin for Claude Code"
if ! { claude plugin marketplace add anthropics/claude-plugins-official \
  && claude plugin install sentry@claude-plugins-official; }; then
  echo "  ⚠  Sentry plugin not installed. In Claude Code, run: /plugin install sentry@claude-plugins-official"
fi

echo ""
echo "Setup complete. The database and the web dev server start automatically"
echo "(postStartCommand). First boot pulls the Postgres image — give it ~60s."
echo "Web: http://localhost:3000"
echo "API: from apps/api, 'dotnet run --project src/FinoboPlatform.Api' — port 4001."
echo "Storybook on demand:  pnpm dev:storybook"
echo ""
echo "Claude Code: run 'claude' — installed globally in this container."
