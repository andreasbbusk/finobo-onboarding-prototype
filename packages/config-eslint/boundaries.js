/**
 * Architecture import boundaries, enforced with `no-restricted-imports`.
 *
 * These back the dependency rules in the root `AGENTS.md`:
 *  - apps cannot import sibling apps
 *  - no client app or shared package holds a database driver or an identity SDK
 *  - packages/api-contracts stays transport-only (no Express/Next/workspace imports)
 *  - packages/ui stays presentational (no apps)
 *  - apps/api's own layering is gated by its .NET build, not here (note below)
 *
 * Each export is a flat-config object you spread into a package's eslint config.
 */

const APP_PACKAGES = ['@finobo/web', '@finobo/storybook', '@finobo/admin']

const NO_SIBLING_APPS = {
  group: APP_PACKAGES,
  message: 'Apps must not import sibling apps. Share code through packages/*.',
}

// An unlisted driver passes, so architecture rule 3 also belongs to review.
// Patterns match path segments, so a local module named after a driver trips this rule.
const NO_DATA_OR_IDENTITY_SDKS = {
  group: [
    'pg',
    'postgres',
    'drizzle-orm',
    '@azure/identity',
    '@azure/storage-*',
    '@azure/msal-*',
    '@microsoft/microsoft-graph-client',
  ],
  message:
    'Only the backend reaches a database or an identity provider. Ask it through @finobo/api-contracts.',
}

/** Client apps (web, storybook, admin, …): no data or identity SDKs, no sibling apps. */
export const clientBoundaries = {
  rules: {
    'no-restricted-imports': ['error', { patterns: [NO_DATA_OR_IDENTITY_SDKS, NO_SIBLING_APPS] }],
  },
}

// NOTE: apps/api's project layering is gated by MustNotReference in its .NET build
// (`error FINOBO001`); a lint rule could only duplicate it less accurately.

/** packages/api-contracts: transport-only. zod is the only runtime dependency. */
export const contractsBoundaries = {
  rules: {
    'no-restricted-imports': [
      'error',
      {
        patterns: [
          NO_DATA_OR_IDENTITY_SDKS,
          {
            group: ['express', 'next', 'next/*', '@finobo/*'],
            message:
              'api-contracts must stay transport-only: no Express, Next.js, or other workspace packages.',
          },
        ],
      },
    ],
  },
}

/** Library packages (i18n, tokens, brand, …): no data or identity SDKs. */
export const libraryBoundaries = {
  rules: {
    'no-restricted-imports': ['error', { patterns: [NO_DATA_OR_IDENTITY_SDKS] }],
  },
}

/** packages/ui: presentational only — no data or identity SDKs, no apps. */
export const uiBoundaries = {
  rules: {
    'no-restricted-imports': ['error', { patterns: [NO_DATA_OR_IDENTITY_SDKS, NO_SIBLING_APPS] }],
  },
}
