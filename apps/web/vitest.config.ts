import path from 'node:path'
import { fileURLToPath } from 'node:url'

import { defineConfig } from 'vitest/config'

const rootDir = path.dirname(fileURLToPath(import.meta.url))

export default defineConfig({
  test: {
    environment: 'node',
    include: ['src/**/tests/**/*.test.ts'],
    setupFiles: ['src/test/setup.ts'],
    env: {
      NODE_ENV: 'test',
      API_URL: 'http://localhost:4001',
      WEB_APP_URL: 'http://localhost:3000',
      TRUSTED_PROXY_SECRET: 'test-proxy-secret',
      ONBOARDING_PROOF_SECRET: 'test-onboarding-proof-secret',
    },
  },
  resolve: {
    alias: [
      {
        find: '~/paraglide/messages.js',
        replacement: path.resolve(rootDir, 'src/test-utils/paraglide-messages.mock.ts'),
      },
      {
        find: '@tanstack/react-start/server-only',
        replacement: path.resolve(rootDir, 'src/test/tanstack-server-only.ts'),
      },
      {
        find: '~',
        replacement: path.resolve(rootDir, 'src'),
      },
    ],
  },
})
