import { BRAND } from '@finobo/brand'
import type { Meta, StoryObj } from '@storybook/react-vite'

const LOGO_SRC = {
  mark: '/brand/finobo-mark.svg',
  lockup: '/brand/finobo-lockup.svg',
} as const

const LOGO_SIZE = {
  mark: { width: 2192, height: 1664 },
  lockup: { width: 1351, height: 645 },
} as const

const meta: Meta = {
  title: 'Foundations / Brand',
  parameters: {
    productSurface: 'room',
    docs: {
      description: {
        component: `
Canonical Finobo brand assets synced from \`@finobo/brand\`.

Logos are served from \`public/brand/\` (static URLs). Fonts are self-hosted via
\`src/fonts/brand-fonts.css\` — no Google Fonts CDN dependency.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj

export const Logos: Story = {
  render: () => (
    <div className="flex flex-col gap-8 p-6">
      <div>
        <p className="mb-3 text-xs text-muted-foreground">Mark</p>
        <img
          src={LOGO_SRC.mark}
          alt={BRAND.logoAlt}
          width={LOGO_SIZE.mark.width}
          height={LOGO_SIZE.mark.height}
          className="h-16 w-auto"
          decoding="async"
        />
      </div>
      <div>
        <p className="mb-3 text-xs text-muted-foreground">Lockup</p>
        <img
          src={LOGO_SRC.lockup}
          alt={BRAND.logoAlt}
          width={LOGO_SIZE.lockup.width}
          height={LOGO_SIZE.lockup.height}
          className="h-10 w-auto"
          decoding="async"
        />
      </div>
    </div>
  ),
}
