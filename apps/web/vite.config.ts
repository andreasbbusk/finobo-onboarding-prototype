import path from 'node:path'
import { fileURLToPath } from 'node:url'

import { paraglideVitePlugin } from '@inlang/paraglide-js'
import { sentryVitePlugin } from '@sentry/vite-plugin'
import tailwindcss from '@tailwindcss/vite'
import { nitroV2Plugin } from '@tanstack/nitro-v2-vite-plugin'
import { tanstackStart } from '@tanstack/react-start/plugin/vite'
import viteReact from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

const rootDir = path.dirname(fileURLToPath(import.meta.url))
const clientOutputDir = path.resolve(rootDir, 'dist/client')

export default defineConfig({
  build: {
    sourcemap: true,
  },
  resolve: {
    alias: {
      '~': path.resolve(rootDir, 'src'),
    },
    dedupe: ['react', 'react-dom'],
  },
  server: {
    port: 3000,
    host: '0.0.0.0',
    // https://app.finobo.dev through the root Caddyfile.
    allowedHosts: ['.finobo.dev'],
  },
  plugins: [
    paraglideVitePlugin({
      project: path.resolve(rootDir, '../../packages/i18n/project.inlang'),
      outdir: path.resolve(rootDir, 'src/paraglide'),
      // Danish only for now: en is still compiled, just never selected (PLAT-740).
      strategy: ['baseLocale'],
      // Paraglide 3's Vite default (virtual-modules) leaves src/paraglide importing virtual: ids,
      // which Playwright's Node loader cannot resolve; the e2e specs import those messages.
      outputStructure: 'message-modules',
    }),
    tanstackStart(),
    nitroV2Plugin({
      preset: 'node-server',
      compatibilityDate: '2026-01-01',
      // lucide-react 1.71 lists a "node" export (CJS) before "import"; the tracer copies only
      // the ESM build, so Node's resolve hits a missing file. Bundling it sidesteps the trace.
      externals: { inline: ['lucide-react'] },
      // Azure's ingress sends files as they are, so the build writes .br and .gz copies and the
      // server picks one by Accept-Encoding: the 823 kB entry chunk otherwise goes out raw.
      compressPublicAssets: { gzip: true, brotli: true },
      publicAssets: [
        // This list replaces the TanStack plugin's default mount for the client output.
        { dir: clientOutputDir, baseURL: '/' },
        // Nitro strips the cache header when a hashed asset is missing from this mount.
        {
          dir: path.join(clientOutputDir, 'assets'),
          baseURL: '/assets',
          maxAge: 31536000,
          fallthrough: false,
        },
      ],
    }),
    viteReact(),
    tailwindcss(),
    sentryVitePlugin({
      org: process.env.SENTRY_ORG,
      project: process.env.SENTRY_PROJECT,
      authToken: process.env.SENTRY_AUTH_TOKEN,
      disable: !process.env.SENTRY_AUTH_TOKEN,
      silent: true,
    }),
  ],
})
