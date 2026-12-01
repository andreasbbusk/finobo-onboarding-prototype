/** `@finobo/brand` — the canonical, typed source of truth for Finobo brand
 * assets and identity metadata. Static files (logos, fonts) are synced into each
 * app's own asset directory by `scripts/sync-assets.ts`; this entrypoint exposes
 * the typed constants consumers import directly.
 *
 * Design *values* (the color palette, font-family names) live in
 * `@finobo/tokens` — the single home for design tokens. Brand derives shared
 * values from there rather than restating them. */
export { BRAND, type BrandMetadata } from './metadata'
export {
  FONT_MANIFEST,
  ALL_FONT_FACES,
  type FontWeight,
  type FontFace,
  type FontDefinition,
  type FontManifest,
} from './fonts'
