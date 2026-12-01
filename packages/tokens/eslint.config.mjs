import { baseConfig } from '@finobo/config-eslint/base'
import { libraryBoundaries } from '@finobo/config-eslint/boundaries'

/** @type {import("eslint").Linter.Config[]} */
export default [...baseConfig, libraryBoundaries]
