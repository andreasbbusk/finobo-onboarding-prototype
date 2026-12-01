import { ALL_FONT_FACES } from './src/fonts'

/** Declarative manifest of which canonical brand files get copied where.
 *
 * `from`/`to` are POSIX paths relative to the repo root. The sync script
 * (`scripts/sync-assets.ts`) reads this manifest and copies each entry into the
 * consuming app. Logos land in each app's `public/brand/` (served as static
 * URLs). Font woff2 files land in each app's `src/fonts/`. Vite apps get a
 * generated `brand-fonts.css` (`@font-face`).
 *
 * Font entries are DERIVED from `ALL_FONT_FACES` rather than hand-listed, so the
 * synced file list can never drift from what `src/fonts.ts` declares. */
export interface SyncEntry {
  from: string
  to: string
}

const PKG = 'packages/brand'

/** Each consuming app's served brand directory for logos (relative to repo root). */
export const APP_BRAND_DIRS = ['apps/web/public/brand', 'apps/storybook/public/brand'] as const

/** Vite apps that receive a generated `brand-fonts.css` (`@font-face`). */
export const CSS_FONT_DIRS = ['apps/web/src/fonts', 'apps/storybook/src/fonts'] as const

/** All font woff2 copy targets (relative to repo root). */
export const APP_FONT_DIRS = CSS_FONT_DIRS

const LOGOS = ['finobo-mark.svg', 'finobo-lockup.svg'] as const

/** Browser icons, served from the web app's root: browsers and crawlers ask for
 * `/favicon.ico` there by default. Rendered from `icon.svg` (the mark, squared). */
const ICONS = ['icon.svg', 'favicon.ico'] as const

/** Strip the `fonts/` prefix from manifest paths for app-local layout. */
function appFontPath(manifestPath: string): string {
  return manifestPath.replace(/^fonts\//, '')
}

export const SYNC_MANIFEST = [
  ...APP_BRAND_DIRS.flatMap((dir) =>
    LOGOS.map((file) => ({
      from: `${PKG}/src/logos/${file}`,
      to: `${dir}/${file}`,
    })),
  ),
  ...ICONS.map((file) => ({
    from: `${PKG}/src/icons/${file}`,
    to: `apps/web/public/${file}`,
  })),
  ...APP_FONT_DIRS.flatMap((dir) =>
    ALL_FONT_FACES.map((face) => ({
      from: `${PKG}/${face.path}`,
      to: `${dir}/${appFontPath(face.path)}`,
    })),
  ),
] satisfies readonly SyncEntry[]
