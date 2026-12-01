# ADR: Shared brand assets via a source package + per-app sync

## Status

Accepted

## Context

Two frontends, `apps/web` (the customer app) and `apps/storybook`, need the same brand
assets (logos, fonts) and the same brand metadata (company name, legal name, logo alt
text, support address). Without a single owner these drift: a logo is updated in one app
but not the other, the company name turns up as a string literal in components, and
nothing types the brand constants.

Both apps are Vite apps, and each serves static files from its own `public/` directory:
`apps/web` through Vite's default `publicDir`, Storybook through
`staticDirs: ['../public']`. Vite takes one `publicDir` per app, and `apps/web/public`
also holds files that belong to the web app alone, so it cannot simply be pointed at a
shared folder. Fonts are a second case: the apps bundle them from `src/fonts/` through
an `@font-face` stylesheet, like any local asset.

We need one canonical source that still ends up as a local copy in each app.

## Decision

Introduce **`packages/brand`** as a **source package** (not a runtime package):

- It exports **typed TypeScript only** — `BRAND` metadata and `FONT_MANIFEST` —
  mirroring the `@finobo/api-contracts` pattern (direct `.ts` exports, `noEmit`,
  no build step). Consumers import these constants; no magic strings.
- **Design values are not duplicated here.** The color palette and font-family
  names live in `@finobo/tokens` (the single home for design tokens). Brand
  _derives_ shared values from tokens — e.g. `FONT_MANIFEST` family names come
  from `tokens.fontFamily` — and owns only what tokens cannot: the asset _files_
  and their manifest, plus identity metadata. Anything needing brand colors
  imports `@finobo/tokens` directly.
- It owns the **canonical asset files** (logo SVGs, fonts) under `src/logos/` and
  `fonts/`.
- A build-time **sync script** (`scripts/sync-assets.ts`, driven by the typed
  `sync.config.ts` manifest) copies each needed file into the consuming app's own
  static directory — logos into `apps/web/public/brand/` and
  `apps/storybook/public/brand/`, font woff2 into each app's `src/fonts/`.
  The sync is **idempotent** (SHA-256 compare; copy only when missing or changed)
  and fails fast (exit 1) on a missing source file.
- The sync runs as a **turbo task** (`sync-brand`) that `build` and `dev` depend
  on, so synced assets always exist before an app build or dev server starts. The
  task is `cache: false` because it writes outside its own package directory
  (into each app's `public/`), which turbo cannot track as cached output.
- Synced output directories are **git-ignored** (each holds only a committed
  `.gitignore`); the canonical files in `packages/brand` are the only tracked
  copies.

The package never gets imported into components for the purpose of serving static
files: components reference their own app-local `public/brand/...` URL path and
import only the typed constants from `@finobo/brand`.

**Fonts are real and self-hosted.** The brand font (Montserrat for display, UI,
and numbers) is open-source under the SIL Open Font License, so we
vendor the woff2 files (latin subset) under `packages/brand/fonts/` alongside each
family's `OFL.txt`. The sync step copies woff2 into each app's `src/fonts/` and
generates a `brand-fonts.css` stylesheet (`@font-face`) from the font manifest,
so apps self-host the fonts with no Google Fonts CDN dependency. The stylesheet
is generated from `FONT_MANIFEST`, so it never drifts from the actual files.

The **logos** are Finobo's own: `finobo-mark.svg` and `finobo-lockup.svg` under
`src/logos/`.

## Alternatives considered

- **Top-level `/assets` folder served directly.** Rejected: `apps/web` has one
  `publicDir`, and its own public files live there.
- **One app "owns" the assets, others reference it.** Rejected: violates the
  no-cross-app-import rule and couples the apps together.
- **Direct cross-package imports of binary assets** (importing SVG/font files from
  `@finobo/brand` into components). Not used. Vite, which both apps run on, resolves
  such an import to a hashed URL, so nothing rules it out; the apps reference logos by
  path (`/brand/finobo-mark.svg`) and load fonts through the generated stylesheet
  instead. Typed constants are imported; files are synced.

## Consequences

**We gain**

- A single canonical source of truth for brand assets and metadata.
- Typed, autocomplete-friendly brand constants with no magic strings, enforced by
  the type system (`satisfies`).
- Each app keeps a self-contained, framework-correct local copy.

**We give up / take on**

- A sync step must run before builds. Mitigated by wiring it into the turbo
  pipeline (`build`/`dev` depend on `sync-brand`), so it is automatic.
- Slightly more pipeline/CI complexity and one more workspace package to maintain.
- Synced files are duplicated on disk per app (acceptable; they are git-ignored).

## Revisit when

- A **third app target** is added (re-evaluate whether copy-on-build still scales).
- We switch to a **CDN** for brand assets (sync-to-local may give way to
  fetch-from-CDN with cache busting).
- The **brand team requests versioned asset delivery** (e.g. multiple concurrent
  brand versions), which would push toward published, versioned artifacts rather
  than a synced source package.
