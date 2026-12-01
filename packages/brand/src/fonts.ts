import { fontFamily } from '@finobo/tokens'

/** Canonical font manifest — the single source of truth for the self-hosted
 * brand font *files*.
 *
 * The actual font files live under `packages/brand/fonts/` (woff2, latin subset,
 * SIL Open Font License — see each family's `OFL.txt`). The sync script copies
 * them into each app's `src/fonts/` directory (bundler-visible for
 * `@font-face`), and the sync manifest derives its font entries from this
 * constant, so the file list can never drift from what is declared here.
 *
 * The family *names* are NOT restated here — they are derived from the
 * `@finobo/tokens` `fontFamily` stacks (the single home for design values), so a
 * loaded font family can never disagree with the family the CSS actually
 * requests. */

/** Extract the primary family name from a CSS `font-family` stack
 * (e.g. `'"Montserrat", sans-serif'` → `'Montserrat'`). */
function primaryFamily(stack: string): string {
  const first = stack.split(',')[0] ?? stack
  return first.trim().replace(/^["']|["']$/g, '')
}

export type FontWeight = 400 | 500 | 600 | 700

export interface FontFace {
  /** CSS `font-weight` value. */
  weight: FontWeight
  /** woff2 path relative to the `packages/brand` package root. */
  path: string
}

export interface FontDefinition {
  /** CSS `font-family` name. */
  family: string
  faces: readonly FontFace[]
}

export interface FontManifest {
  heading: FontDefinition
  body: FontDefinition
}

const MONTSERRAT_FACES = [
  { weight: 400, path: 'fonts/montserrat/montserrat-400.woff2' },
  { weight: 500, path: 'fonts/montserrat/montserrat-500.woff2' },
  { weight: 600, path: 'fonts/montserrat/montserrat-600.woff2' },
  { weight: 700, path: 'fonts/montserrat/montserrat-700.woff2' },
] as const satisfies readonly FontFace[]

const montserratFamily = primaryFamily(fontFamily.body)

export const FONT_MANIFEST = {
  heading: {
    family: primaryFamily(fontFamily.heading),
    faces: MONTSERRAT_FACES.filter((face) => face.weight >= 600),
  },
  body: {
    family: montserratFamily,
    faces: MONTSERRAT_FACES,
  },
} satisfies FontManifest

/** Every declared font face across all families, flattened and de-duplicated
 * by family + weight + path. */
export const ALL_FONT_FACES: readonly { family: string; weight: FontWeight; path: string }[] =
  Array.from(
    new Map(
      [
        ...FONT_MANIFEST.heading.faces.map((face) => ({
          family: FONT_MANIFEST.heading.family,
          ...face,
        })),
        ...FONT_MANIFEST.body.faces.map((face) => ({
          family: FONT_MANIFEST.body.family,
          ...face,
        })),
      ].map((face) => [`${face.family}:${face.weight}:${face.path}`, face]),
    ).values(),
  )
