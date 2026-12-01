import eslintReact from '@eslint-react/eslint-plugin'
import reactHooks from 'eslint-plugin-react-hooks'

import { baseConfig } from './base.js'

/**
 * ESLint flat config for internal React libraries (ui, tokens).
 *
 * @type {import("eslint").Linter.Config[]}
 */
export const reactInternalConfig = [
  ...baseConfig,
  {
    plugins: {
      'react-hooks': reactHooks,
      '@eslint-react': eslintReact,
    },
    rules: {
      ...reactHooks.configs.recommended.rules,
      '@eslint-react/no-nested-component-definitions': 'error',
    },
  },
]

export default reactInternalConfig
