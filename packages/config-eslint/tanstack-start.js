import eslintReact from '@eslint-react/eslint-plugin'
import reactHooks from 'eslint-plugin-react-hooks'

import { baseConfig } from './base.js'

/**
 * ESLint flat config for TanStack Start / Vite React apps.
 *
 * @type {import("eslint").Linter.Config[]}
 */
export const tanstackStartConfig = [
  ...baseConfig,
  {
    ignores: ['**/.output/**', '**/.nitro/**', '**/dist/**', '**/routeTree.gen.ts'],
  },
  {
    plugins: {
      'react-hooks': reactHooks,
      '@eslint-react': eslintReact,
    },
    rules: {
      ...reactHooks.configs.recommended.rules,
      '@eslint-react/no-nested-component-definitions': 'error',
      // apps/web has no console.* (error-handling skill).
      'no-console': 'error',
    },
  },
]

export default tanstackStartConfig
