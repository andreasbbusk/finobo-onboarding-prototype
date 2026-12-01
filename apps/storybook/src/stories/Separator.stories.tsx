import { Separator } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof Separator> = {
  title: 'Layout & Surfaces / Separator',
  component: Separator,
  tags: ['autodocs'],
  argTypes: {
    orientation: {
      control: 'select',
      options: ['horizontal', 'vertical'],
    },
  },
  parameters: {
    docs: {
      description: {
        component: `
Visual divider built on Base UI Separator.

- \`orientation="horizontal"\` (default) — full-width horizontal rule.
- \`orientation="vertical"\` — inline vertical divider; parent must have a defined height.
- The separator is always announced. Do not use it for decoration that should stay silent.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof Separator>

export const Horizontal: Story = {
  render: () => (
    <div className="flex flex-col gap-4 w-72">
      <p className="text-sm text-foreground">First section</p>
      <Separator />
      <p className="text-sm text-foreground">Second section</p>
    </div>
  ),
}

export const Vertical: Story = {
  render: () => (
    <div className="flex h-8 items-center gap-3">
      <span className="text-sm text-foreground">Profile</span>
      <Separator orientation="vertical" />
      <span className="text-sm text-foreground">Settings</span>
      <Separator orientation="vertical" />
      <span className="text-sm text-foreground">Sign out</span>
    </div>
  ),
  parameters: {
    docs: {
      description: {
        story:
          'Vertical separators work well in nav bars or inline lists. The parent needs a fixed height.',
      },
    },
  },
}

export const InList: Story = {
  render: () => (
    <div className="flex w-72 flex-col overflow-hidden">
      {['Personal loan', 'Car loan', 'Home improvement loan', 'Student loan'].map(
        (item, i, arr) => (
          <div key={item}>
            <div className="px-5 py-3 text-sm text-foreground">{item}</div>
            {i < arr.length - 1 && <Separator />}
          </div>
        ),
      )}
    </div>
  ),
  parameters: {
    docs: {
      description: {
        story:
          'Use Separator between list items instead of borders on each item to avoid double lines.',
      },
    },
  },
}
