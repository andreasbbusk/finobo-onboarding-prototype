import { readdirSync } from 'node:fs'
import { join, relative } from 'node:path'

import { clientBoundaries } from '@finobo/config-eslint/boundaries'
import { tanstackStartConfig } from '@finobo/config-eslint/tanstack-start'

// The app's internal architecture rules, documented in src/features/AGENTS.md.

const SERVER_FN_ONLY_IN_FUNCTIONS_FILES = {
  selector:
    "ImportDeclaration[source.value='@tanstack/react-start'] > ImportSpecifier[imported.name='createServerFn']",
  message:
    'Server function placement: createServerFn appears only in *.functions.ts. Move this createServerFn into the feature’s [feature].functions.ts.',
}

const COMPONENTS_IMPORT_ONLY_TYPES_FROM_CLIENT = {
  selector:
    "ImportDeclaration[source.value='@finobo/api-contracts/generated/client'][importKind='value'] > :matches(ImportSpecifier[importKind='value'], ImportDefaultSpecifier, ImportNamespaceSpecifier)",
  message:
    'Components type-only client: components import only types from @finobo/api-contracts/generated/client. Use `import type`, and call the API through the feature’s server functions.',
}

// A per-folder `no-restricted-imports` replaces the one clientBoundaries sets, so carry its patterns along.
const boundaryPatterns = clientBoundaries.rules['no-restricted-imports'][1].patterns

// Likewise a `no-restricted-syntax` here replaces the shared one (the enum ban), so carry its selectors along.
const baseSyntaxRules = tanstackStartConfig.flatMap(
  (config) => config.rules?.['no-restricted-syntax']?.slice(1) ?? [],
)

const escapeRegex = (s) => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')

// Paths stay relative to this file, as `files` globs are, whatever the working directory.
const subdirectories = (dir) =>
  readdirSync(join(import.meta.dirname, dir), { withFileTypes: true })
    .filter((entry) => entry.isDirectory())
    .map((entry) => join(dir, entry.name))

const allDirectories = (dir) => [dir, ...subdirectories(dir).flatMap(allDirectories)]

// One block per folder under a feature, so each relative path to routes/ or another feature is exact.
const featureIsolation = subdirectories('src/features').flatMap((feature) => {
  const forbidden = ['src/routes', ...subdirectories('src/features')].filter(
    (target) => target !== feature && target !== 'src/features/auth',
  )
  return allDirectories(feature).map((dir) => {
    const specifiers = forbidden.flatMap((target) => [
      target.replace(/^src/, '~'),
      relative(dir, target),
    ])
    return {
      files: [`${dir}/*.{ts,tsx}`],
      rules: {
        'no-restricted-imports': [
          'error',
          {
            patterns: [
              ...boundaryPatterns,
              {
                regex: `^(${specifiers.map(escapeRegex).join('|')})(/|$)`,
                message:
                  'Feature isolation: a feature imports neither routes/ nor another feature (features/auth excepted). Move the shared code to src/lib or src/components, or into features/auth if it is auth.',
              },
            ],
          },
        ],
      },
    }
  })
})

/** @type {import("eslint").Linter.Config[]} */
export default [
  ...tanstackStartConfig,
  clientBoundaries,
  {
    files: ['src/**/*.{ts,tsx}'],
    ignores: ['src/**/*.functions.ts'],
    rules: {
      'no-restricted-syntax': ['error', ...baseSyntaxRules, SERVER_FN_ONLY_IN_FUNCTIONS_FILES],
    },
  },
  {
    files: ['src/**/components/**/*.{ts,tsx}'],
    rules: {
      'no-restricted-syntax': [
        'error',
        ...baseSyntaxRules,
        SERVER_FN_ONLY_IN_FUNCTIONS_FILES,
        COMPONENTS_IMPORT_ONLY_TYPES_FROM_CLIENT,
      ],
    },
  },
  ...featureIsolation,
  {
    ignores: [
      'src/paraglide/**',
      '.output/**',
      '.nitro/**',
      'dist/**',
      'routeTree.gen.ts',
      'test-results/**',
      'playwright-report/**',
    ],
  },
  {
    // Playwright fixtures take a `use` callback and need an empty destructuring pattern to opt out of fixtures.
    files: ['e2e/**'],
    rules: { 'react-hooks/rules-of-hooks': 'off', 'no-empty-pattern': 'off' },
  },
]
