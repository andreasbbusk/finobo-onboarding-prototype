import { createRequire } from 'node:module'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

import { storybookTest } from '@storybook/addon-vitest/vitest-plugin'
import { playwright } from '@vitest/browser-playwright'
import { defineConfig } from 'vitest/config'

const dirname = path.dirname(fileURLToPath(import.meta.url))

// @finobo/ui's deps are not installed on this app (pnpm). Vite's dep optimizer
// resolves `optimizeDeps.include` from here, so point those names at the copy
// the UI package already has.
const requireFromUi = createRequire(path.resolve(dirname, '../../packages/ui/package.json'))

function uiPackageEntry(name: string) {
  return requireFromUi.resolve(name)
}

function uiPackageDir(name: string) {
  return `${path.dirname(requireFromUi.resolve(`${name}/package.json`))}/`
}

export default defineConfig({
  test: {
    projects: [
      {
        plugins: [
          storybookTest({
            configDir: path.join(dirname, '.storybook'),
          }),
        ],
        resolve: {
          alias: [
            { find: '@base-ui/react/', replacement: uiPackageDir('@base-ui/react') },
            {
              find: 'class-variance-authority',
              replacement: uiPackageEntry('class-variance-authority'),
            },
            { find: 'clsx', replacement: uiPackageEntry('clsx') },
            {
              find: 'react-day-picker/locale',
              replacement: uiPackageEntry('react-day-picker/locale'),
            },
            { find: 'react-day-picker', replacement: uiPackageEntry('react-day-picker') },
            { find: 'tailwind-merge', replacement: uiPackageEntry('tailwind-merge') },
          ],
        },
        // Vitest 5 reloads the browser when Vite discovers deps mid-run, which
        // drops the test runner. List the deps the first cold run optimized.
        optimizeDeps: {
          include: [
            '@base-ui/react/accordion',
            '@base-ui/react/avatar',
            '@base-ui/react/button',
            '@base-ui/react/checkbox',
            '@base-ui/react/checkbox-group',
            '@base-ui/react/dialog',
            '@base-ui/react/drawer',
            '@base-ui/react/field',
            '@base-ui/react/input',
            '@base-ui/react/menu',
            '@base-ui/react/number-field',
            '@base-ui/react/otp-field',
            '@base-ui/react/popover',
            '@base-ui/react/radio',
            '@base-ui/react/radio-group',
            '@base-ui/react/select',
            '@base-ui/react/separator',
            '@base-ui/react/slider',
            '@base-ui/react/switch',
            '@base-ui/react/tabs',
            '@base-ui/react/toast',
            '@base-ui/react/tooltip',
            '@storybook/addon-a11y/preview',
            '@storybook/react-vite',
            'class-variance-authority',
            'clsx',
            'lucide-react',
            'motion/react',
            'react-day-picker',
            'react-day-picker/locale',
            'tailwind-merge',
          ],
        },
        test: {
          name: 'storybook',
          fileParallelism: false,
          // Isolate-off + no Chromium sandbox: Storybook's CI guidance, and
          // Docker/GHA runners cannot use the default sandbox.
          isolate: false,
          browser: {
            enabled: true,
            provider: playwright({
              launchOptions: {
                args: ['--no-sandbox', '--disable-setuid-sandbox'],
              },
            }),
            headless: true,
            instances: [{ browser: 'chromium' }],
          },
          setupFiles: ['.storybook/vitest.setup.ts'],
        },
      },
    ],
  },
})
