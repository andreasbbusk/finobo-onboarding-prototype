#!/usr/bin/env bash
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$REPO_ROOT"

# Docker creates named volumes (node_modules, /pnpm-store, and every build-cache
# volume from docker-compose.yml) owned by root:root. We run as the non-root `node`
# user — uid-remapped to the host user via updateRemoteUserUID — so we must take
# ownership of each volume mountpoint or pnpm install, Turbo, and builds can't write.
# `node` has passwordless sudo in the typescript-node base image.
echo "==> Taking ownership of named volumes"
sudo chown -R "$(id -u):$(id -g)" \
  /pnpm-store \
  node_modules \
  .turbo .pnpm-store \
  apps/web/.output apps/web/dist apps/web/.nitro apps/web/.turbo \
  apps/storybook/storybook-static apps/storybook/.turbo \
  2>/dev/null || true
