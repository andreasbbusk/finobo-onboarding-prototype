import { baseConfig } from '@finobo/config-eslint/base'
import { contractsBoundaries } from '@finobo/config-eslint/boundaries'

/** @type {import("eslint").Linter.Config[]} */
export default [
  ...baseConfig,
  // Generator output is not reviewed as source: it is rewritten wholesale by
  // `pnpm generate`, and a lint fix applied to it would be eaten by the next run.
  // `pnpm typecheck` still covers it, which is the check that matters here.
  { ignores: ['generated/**', '__fixtures__/generated/**'] },
  // Scripts and tests compile under tsconfig.tools.json, which the project service does not find.
  {
    files: ['**/*.ts'],
    languageOptions: {
      parserOptions: {
        projectService: false,
        project: ['./tsconfig.json', './tsconfig.tools.json'],
        tsconfigRootDir: import.meta.dirname,
      },
    },
  },
  // Scope the transport-only restriction to source — the eslint config itself
  // legitimately imports @finobo/config-eslint. `next` and workspace imports are
  // banned in everything that ships to the clients.
  { files: ['shared/**/*.ts', 'client/**/*.ts', 'overlays/**/*.ts'], ...contractsBoundaries },
]
