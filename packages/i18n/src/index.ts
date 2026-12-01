/**
 * Shared locale metadata for all Finobo clients (web, marketing, future
 * admin/mobile).
 *
 * The translation catalog itself lives in `./messages/{locale}.json` and is the
 * single source of truth. Each app compiles its own Paraglide runtime from the
 * inlang project in this package (`project.inlang/`) — the runtime is
 * framework-specific (Next.js vs Expo), so it is generated per consumer rather
 * than shipped from here.
 */

export const baseLocale = 'da' as const

export const locales = ['da', 'en'] as const

export type Locale = (typeof locales)[number]

export const isLocale = (value: string): value is Locale =>
  (locales as readonly string[]).includes(value)
