import { Avatar, AvatarFallback } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof Avatar> = {
  title: 'Data display / Avatar',
  component: Avatar,
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Round picture of a person, falling back to their initial. Always render an \`AvatarFallback\`,
even next to an \`AvatarImage\` — it shows while the image loads and if it fails.

**Brand rules:**
- The fallback is Action Coral with white text, and marks the signed-in person.
- Next to a visible name the avatar is decorative: mark it \`aria-hidden\`.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof Avatar>

export const Default: Story = {
  render: (args) => (
    <Avatar {...args}>
      <AvatarFallback>A</AvatarFallback>
    </Avatar>
  ),
}

export const Sizes: Story = {
  render: () => (
    <div className="flex items-center gap-3 p-4">
      <Avatar size="sm">
        <AvatarFallback>A</AvatarFallback>
      </Avatar>
      <Avatar size="md">
        <AvatarFallback>A</AvatarFallback>
      </Avatar>
    </div>
  ),
}
