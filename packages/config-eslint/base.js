import js from '@eslint/js'
import eslintConfigPrettier from 'eslint-config-prettier'
import tseslint from 'typescript-eslint'

/**
 * Shared ESLint flat config for all Finobo workspaces.
 *
 * Architectural import-boundary rules (no cross-app imports, clients cannot
 * import apps/api, etc.) are layered on top of this in a later phase — keep
 * this base focused on general correctness.
 *
 * @type {import("eslint").Linter.Config[]}
 */
export const baseConfig = tseslint.config(
  {
    ignores: [
      '**/dist/**',
      '**/.next/**',
      '**/.output/**',
      '**/.nitro/**',
      '**/coverage/**',
      '**/paraglide/**',
      '**/node_modules/**',
    ],
  },
  js.configs.recommended,
  ...tseslint.configs.recommended,
  eslintConfigPrettier,
  {
    rules: {
      // Honour the `_`-prefix convention for intentionally-unused bindings
      // (matches the behaviour the codebase relied on under Biome).
      '@typescript-eslint/no-unused-vars': [
        'error',
        {
          argsIgnorePattern: '^_',
          varsIgnorePattern: '^_',
          caughtErrorsIgnorePattern: '^_',
        },
      ],
      // `typeof import()` stays legal: vi.mock's importOriginal<typeof import('…')>() and
      // generated-contracts.smoke.ts's `typeof import()` type aliases need it.
      '@typescript-eslint/consistent-type-imports': [
        'error',
        { disallowTypeAnnotations: false, fixStyle: 'inline-type-imports' },
      ],
      'no-restricted-syntax': [
        'error',
        {
          selector: 'TSEnumDeclaration',
          message: 'Use a union of string literals instead of an enum.',
        },
      ],
      'max-lines-per-function': [
        'warn',
        { max: 30, skipBlankLines: true, skipComments: true, IIFEs: true },
      ],
    },
  },
  {
    files: ['**/*.{ts,tsx,mts,cts}'],
    languageOptions: { parserOptions: { projectService: true } },
    rules: {
      '@typescript-eslint/no-floating-promises': 'error',
    },
  },
  // Root tool configs (tsup, vitest) sit outside some workspaces' tsconfig.
  { files: ['*.config.ts'], ...tseslint.configs.disableTypeChecked },
)

export default baseConfig
