import { baseConfig } from '@finobo/config-eslint/base'
import { libraryBoundaries } from '@finobo/config-eslint/boundaries'

/** @type {import("eslint").Linter.Config[]} */
export default [
  ...baseConfig,
  libraryBoundaries,
  // HubSpot runs these as CommonJS on Node and rejects require() anywhere but top level.
  {
    files: ['**/*.cjs'],
    languageOptions: {
      sourceType: 'commonjs',
      globals: { console: 'readonly', setTimeout: 'readonly', URL: 'readonly' },
    },
    rules: { '@typescript-eslint/no-require-imports': 'off' },
  },
]
