import { clientBoundaries } from '@finobo/config-eslint/boundaries'
import { reactInternalConfig } from '@finobo/config-eslint/react-internal'

/** @type {import("eslint").Linter.Config[]} */
export default [
  ...reactInternalConfig,
  clientBoundaries,
  {
    ignores: ['storybook-static/**', '.storybook-static/**'],
  },
]
