import { defineConfig } from 'tsup'

export default defineConfig({
  entry: { index: 'src/index.ts' },
  format: ['cjs', 'esm'],
  dts: true,
  clean: true,
  // CSS is shipped as-is; tsup just copies it
  loader: { '.css': 'copy' },
})
