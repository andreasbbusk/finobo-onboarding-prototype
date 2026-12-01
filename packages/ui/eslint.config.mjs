import { uiBoundaries } from '@finobo/config-eslint/boundaries'
import { reactInternalConfig } from '@finobo/config-eslint/react-internal'

/** @type {import("eslint").Linter.Config[]} */
export default [
  ...reactInternalConfig,
  uiBoundaries,
  {
    rules: {
      // Test setup and component files lean on testing-library globals.
      '@typescript-eslint/no-explicit-any': 'off',
    },
  },
]
