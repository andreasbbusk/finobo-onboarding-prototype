import type { StorybookConfig } from '@storybook/react-vite'
import { mergeConfig } from 'vite'

const config: StorybookConfig = {
  stories: ['../src/**/*.stories.@(ts|tsx|mdx)'],
  staticDirs: ['../public'],
  addons: ['@storybook/addon-docs', '@storybook/addon-a11y', '@storybook/addon-vitest'],
  // https://storybook.finobo.dev through the root Caddyfile.
  core: { allowedHosts: ['.finobo.dev'] },
  framework: {
    name: '@storybook/react-vite',
    options: {},
  },
  async viteFinal(config) {
    const { default: tailwindcss } = await import('@tailwindcss/vite')
    const merged = mergeConfig(config, {
      plugins: [tailwindcss()],
    })
    // Storybook pins the HMR socket's client port to 6006. Without it the client uses the
    // page's port, so hot reload works on localhost:6006 and through Caddy on 443 alike.
    if (typeof merged.server?.hmr === 'object') delete merged.server.hmr.port
    return merged
  },
}

export default config
