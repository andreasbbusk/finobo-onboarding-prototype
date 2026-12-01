import { Badge } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof Badge> = {
  title: 'Feedback / Badge',
  component: Badge,
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Pill-shaped label for status, category, or context markers.

**Brand rules:**
- Never use all-caps inside a badge.
- The \`default\` variant (ink + white text) is preferred for neutral context markers.
- Use \`primary\` (Action Coral) for the ask, not for success.
- Use \`success\` (Sage) for done. White text. Never the CTA.
- Use \`destructive\` for error or negative states. Never coral.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof Badge>

export const Default: Story = {
  args: { children: 'New', variant: 'default' },
}

export const Primary: Story = {
  args: { children: 'Saved', variant: 'primary' },
}

export const Destructive: Story = {
  args: { children: 'Error', variant: 'destructive' },
}

export const Success: Story = {
  args: { children: 'Approved', variant: 'success' },
}

export const Muted: Story = {
  args: { children: 'Draft', variant: 'muted' },
}

export const AllVariants: Story = {
  render: () => (
    <div className="flex flex-wrap gap-2 p-4">
      <Badge variant="default">Customer case</Badge>
      <Badge variant="primary">Saved</Badge>
      <Badge variant="success">Approved</Badge>
      <Badge variant="destructive">Rejected</Badge>
      <Badge variant="muted">Draft</Badge>
    </div>
  ),
}
