import { ScrollArea } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof ScrollArea> = {
  title: 'Layout & Surfaces / ScrollArea',
  component: ScrollArea,
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Vertical scroll region built on Base UI Scroll Area.

\`className\` is applied to the viewport. Pass \`max-h-*\` there so the list scrolls.
A height on the root does not cap an auto-height parent.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof ScrollArea>

const overflowRows = Array.from({ length: 20 }, (_, index) => `Row ${index + 1}`)

export const Overflow: Story = {
  render: () => (
    <ScrollArea className="max-h-72">
      <div className="flex w-72 flex-col gap-2">
        {overflowRows.map((row) => (
          <p key={row} className="text-sm text-foreground">
            {row}
          </p>
        ))}
      </div>
    </ScrollArea>
  ),
  parameters: {
    docs: {
      description: {
        story: 'Twenty rows under max-h-72. The list is taller than the cap, so the thumb shows.',
      },
    },
  },
}

export const Fits: Story = {
  render: () => (
    <ScrollArea className="max-h-72">
      <div className="flex w-72 flex-col gap-2">
        <p className="text-sm text-foreground">First row</p>
        <p className="text-sm text-foreground">Second row</p>
      </div>
    </ScrollArea>
  ),
  parameters: {
    docs: {
      description: {
        story: 'Same cap, two short rows. The region stays as tall as its content.',
      },
    },
  },
}
