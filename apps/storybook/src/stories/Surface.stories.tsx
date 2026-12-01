import { Surface } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof Surface> = {
  title: 'Layout & Surfaces / Surface',
  component: Surface,
  tags: ['autodocs'],
  parameters: { productSurface: 'room' },
}

export default meta
type Story = StoryObj<typeof Surface>

export const Default: Story = {
  render: () => (
    <div className="flex flex-col gap-4">
      <Surface variant="default">
        <p className="font-semibold">Default surface (white)</p>
        <p className="mt-1 text-sm text-muted-foreground">
          Use for most content blocks, forms, and data areas.
        </p>
      </Surface>
      <Surface variant="muted">
        <p className="font-semibold">Muted surface (beige)</p>
        <p className="mt-1 text-sm text-muted-foreground">
          Use for secondary content areas or sidebars.
        </p>
      </Surface>
      <Surface variant="dark">
        <p className="font-semibold">Dark surface (dark blue)</p>
        <p className="mt-1 text-sm text-secondary-foreground">
          Use for hero sections, navigation, or emphasis areas.
        </p>
      </Surface>
    </div>
  ),
}
