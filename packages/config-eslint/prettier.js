/**
 * Shared Prettier config. Mirrors the formatting the codebase used under Biome
 * (2-space indent, 100 print width, single quotes, no semicolons).
 *
 * @type {import("prettier").Config}
 */
export const prettierConfig = {
  semi: false,
  singleQuote: true,
  printWidth: 100,
  tabWidth: 2,
  trailingComma: 'all',
}

export default prettierConfig
