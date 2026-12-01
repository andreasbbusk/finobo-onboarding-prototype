# Base: Microsoft devcontainer image for TypeScript + Node (the .nvmrc major) on Debian 13 (trixie).
# bump: https://mcr.microsoft.com/v2/devcontainers/typescript-node/tags/list
FROM mcr.microsoft.com/devcontainers/typescript-node:5.2.7-26-trixie

USER root

# Danish time, where every customer is. CI and Azure stay on UTC, so tests must pass in both.
RUN ln -sf /usr/share/zoneinfo/Europe/Copenhagen /etc/localtime \
    && echo Europe/Copenhagen > /etc/timezone

# GitHub CLI — pinned. post-create.sh uses `gh auth setup-git` to configure git
# credentials from the bind-mounted host gh auth.
# bump: https://github.com/cli/cli/releases
ARG GH_CLI_VERSION=2.100.0
ARG GH_CLI_SHA256_AMD64=698c8d88cc19cc92bfe96bad58d10b2a5b274c52433d6dc57799c81f6139d5fc
ARG GH_CLI_SHA256_ARM64=33ccd2ad7ce639c927e1cb209e36555b0e1fbb89f7a38239c0568040ec758612

RUN set -eux; \
    ARCH=$(dpkg --print-architecture); \
    case "$ARCH" in \
      amd64) SHA256="$GH_CLI_SHA256_AMD64" ;; \
      arm64) SHA256="$GH_CLI_SHA256_ARM64" ;; \
      *) echo "Unsupported arch: $ARCH" >&2; exit 1 ;; \
    esac; \
    curl -fsSL -o /tmp/gh.deb \
      "https://github.com/cli/cli/releases/download/v${GH_CLI_VERSION}/gh_${GH_CLI_VERSION}_linux_${ARCH}.deb"; \
    echo "${SHA256}  /tmp/gh.deb" | sha256sum -c -; \
    dpkg -i /tmp/gh.deb; \
    rm /tmp/gh.deb

# pnpm — the version is package.json "packageManager". The compose build
# context is the repo root so this copy sees that file.
COPY package.json ./
# Node 25+ no longer bundles corepack, so npm installs that exact pnpm. This also
# replaces the pnpm the base image ships.
RUN npm install -g "$(node -p "require('./package.json').packageManager")"

# Claude Code CLI — deliberately unpinned: it always runs the latest release, and
# the auto-updater (devcontainer.json) keeps it there after the build. Installed
# globally (under /usr/local, runnable by any user). Bind-mounts from the host use
# ~/.claude and ~/.config/gh as mountpoints.
RUN npm install -g @anthropic-ai/claude-code

# Bruno CLI — pinned globally. Runs the apps/api Bruno collection headlessly
# (`bru run --env Local`) to smoke-test the HTTP surface from the terminal/CI.
# bump: https://www.npmjs.com/package/@usebruno/cli
ARG BRUNO_CLI_VERSION=4.1.0
RUN npm install -g "@usebruno/cli@${BRUNO_CLI_VERSION}"

# Make the global npm tree group-writable for the `npm` group (gid 999, which the
# non-root `node` user belongs to in the base image). The prefix itself is already
# 2775 node:npm, but packages installed by root above land 2755 root:npm — so a
# non-root user can't replace them and Claude Code's auto-updater dies with EACCES
# on `npm install -g @anthropic-ai/claude-code@latest`. Group-write + setgid on
# every directory means any user in the `npm` group can update in place, and new
# files inherit the group.
RUN set -eux; \
    chgrp -R npm /usr/local/share/npm-global; \
    chmod -R g+w /usr/local/share/npm-global; \
    find /usr/local/share/npm-global -type d -exec chmod g+s {} +

# libsecret + a Secret Service implementation (gnome-keyring) + a session D-Bus.
# Claude Code's "secureStorage" layer stores sensitive MCP OAuth tokens (e.g. the
# Atlassian server) via libsecret on Linux. Without these, the binary logs
# "libsecret not available", writes accessToken="" to ~/.claude/.credentials.json,
# and forces re-auth on every container restart. Claude's own OAuth uses a
# different file-backed code path which is why it survives without libsecret.
RUN apt-get update \
    && apt-get install -y --no-install-recommends \
        libsecret-1-0 \
        gnome-keyring \
        dbus-x11 \
    && rm -rf /var/lib/apt/lists/*

# Pre-create config dirs as bind-mount targets under the non-root user's home and
# hand them to `node`, so the uid-matched remoteUser can write them.
# ~/.local/share/keyrings holds the gnome-keyring database; it's bind-mounted from
# ~/.claude-keyrings-devcontainer on the host so MCP OAuth tokens survive container
# rebuilds (same pattern as ~/.claude and ~/.config/gh).
# The chown covers ~/.local, not just the keyrings leaf: mkdir -p creates
# ~/.local and ~/.local/share as root, and anything else that wants a directory
# under there later (NuGet's http cache is the one that caught us) then fails
# with EACCES for the node user.
RUN mkdir -p /home/node/.claude /home/node/.config/gh /home/node/.local/share/keyrings \
    && chown -R node:node /home/node/.claude /home/node/.config/gh /home/node/.local

# Chromium's system libraries (libnspr4 and friends) for the Storybook browser tests.
# Pinned to the playwright version in pnpm-lock.yaml; keep it in step when that bumps.
# bump: https://www.npmjs.com/package/playwright
ARG PLAYWRIGHT_VERSION=1.62.1
RUN npx --yes "playwright@${PLAYWRIGHT_VERSION}" install-deps chromium \
    && rm -rf /var/lib/apt/lists/* /root/.npm
