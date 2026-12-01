# syntax=docker/dockerfile:1.7
#
# The image the web Container App runs. Built and pushed by
# .github/workflows/publish-image.yml; the tag it is pushed under is what
# bicep/web.bicep receives as containerImageTag (D90). Context is the repo root,
# not apps/web — @finobo/web is a pnpm workspace package.

# Node Active LTS (the .nvmrc major, trixie-slim), pinned by digest.
FROM node:26.13.1-trixie-slim@sha256:615a27817f7b9508f0de73eb1cc8fc8894ab122bee56c1a7a568b72cd1032067 AS base
WORKDIR /app
ENV PNPM_HOME="/pnpm"
ENV PATH="$PNPM_HOME:$PATH"
# package.json "packageManager" is the pnpm pin.
COPY package.json ./
# Node 25+ no longer bundles corepack, so npm installs that exact pnpm.
RUN npm install -g "$(node -p "require('./package.json').packageManager")"

FROM base AS pruner
COPY . .
# 2.10.9 is the turbo already locked in this repo. 2.5.4 cannot read the
# two-document lockfile this repo's pnpm writes, so prune exits before install.
RUN pnpm dlx turbo@2.10.9 prune @finobo/web --docker

FROM base AS installer
COPY --from=pruner /app/out/json/ .
COPY --from=pruner /app/out/pnpm-lock.yaml ./pnpm-lock.yaml
COPY --from=pruner /app/pnpm-workspace.yaml ./pnpm-workspace.yaml
COPY --from=pruner /app/.npmrc ./.npmrc
RUN pnpm install --frozen-lockfile

FROM installer AS builder
COPY --from=pruner /app/out/full/ .
COPY turbo.json ./
# turbo prune copies workspace packages only, and packages/pii-redaction bundles the API's rules file.
COPY apps/api/pii-redaction.json apps/api/
# Runtime URLs and secrets are injected by the Container App — nothing env-specific
# is baked here so prod can run the image staging ran, by digest.
# The PostHog token is not env-specific: every environment shares one project, and the
# browser tells them apart by host (src/lib/analytics/app-hosts.ts). Vite inlines it at
# build time. publish-image.yml passes it for web; any other build gets no analytics.
ARG VITE_POSTHOG_PROJECT_TOKEN
# The Sentry DSN is public and one value for every environment; each event names its environment.
ARG VITE_SENTRY_DSN
# The tag this image is pushed under, which the server and the browser both report as their release.
ARG VITE_SENTRY_RELEASE
# Turbo builds @finobo/tokens and syncs the brand assets before Vite builds web.
RUN pnpm exec turbo run build --filter=@finobo/web

FROM node:26.13.1-trixie-slim@sha256:615a27817f7b9508f0de73eb1cc8fc8894ab122bee56c1a7a568b72cd1032067 AS runner
WORKDIR /app
ENV NODE_ENV=production
ENV HOST=0.0.0.0
ENV PORT=8080
RUN groupadd --system --gid 1001 nodejs \
  && useradd --system --uid 1001 --gid nodejs web
COPY --from=builder --chown=web:nodejs /app/apps/web/.output/ ./
USER web
EXPOSE 8080
CMD ["node", "server/index.mjs"]
